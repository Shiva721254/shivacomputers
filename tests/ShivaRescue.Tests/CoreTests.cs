using System.Text.Json;
using ShivaRescue.Core;
using ShivaRescue.Domain;

namespace ShivaRescue.Tests;

public class RedactorTests
{
    [Fact]
    public void Product_key_keeps_only_the_last_five_characters() =>
        Assert.Equal("*****-*****-*****-*****-VWXY9", Redactor.MaskProductKey("ABCDE-FGHIJ-KLMNO-PQRST-VWXY9"));

    [Fact]
    public void Scrub_masks_product_keys_and_removes_recovery_keys_in_free_text()
    {
        const string text = "key ABCDE-FGHIJ-KLMNO-PQRST-VWXY9 and recovery 123456-234567-345678-456789-567890-678901-789012-890123 done";
        var scrubbed = Redactor.Scrub(text);

        Assert.DoesNotContain("ABCDE-FGHIJ", scrubbed, StringComparison.Ordinal);
        Assert.Contains("*****-*****-*****-*****-VWXY9", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("123456-234567", scrubbed, StringComparison.Ordinal);
        Assert.Contains("[BitLocker recovery key removed]", scrubbed, StringComparison.Ordinal);
    }

    [Fact]
    public void Scrub_leaves_ordinary_text_alone() =>
        Assert.Equal("SAMPLE NVMe SSD 512GB · 104% used", Redactor.Scrub("SAMPLE NVMe SSD 512GB · 104% used"));
}

public class SerialHasherTests
{
    [Fact]
    public void Same_serial_gives_same_hash_regardless_of_case_and_spaces() =>
        Assert.Equal(Fixtures.Hasher.Hash("abc123"), Fixtures.Hasher.Hash("  ABC123 "));

    [Fact]
    public void Hash_does_not_contain_the_serial()
    {
        var hash = Fixtures.Hasher.Hash("SAMPLE0000000001")!;
        Assert.StartsWith("hmac:", hash, StringComparison.Ordinal);
        Assert.DoesNotContain("SAMPLE", hash, StringComparison.Ordinal);
        Assert.Equal(21, hash.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("To Be Filled By O.E.M.")]
    [InlineData("Default string")]
    public void Placeholder_serials_are_not_hashed(string? serial) => Assert.Null(Fixtures.Hasher.Hash(serial));

    [Fact]
    public void Short_keys_are_rejected() => Assert.Throws<ArgumentException>(() => new SerialHasher(new byte[8]));
}

public class OrchestratorTests
{
    private sealed class StubCheck(string id, Func<CancellationToken, Task<IReadOnlyList<Finding>>> run, TimeSpan? timeout = null) : IDiagnosticCheck
    {
        public string Id => id;

        public string Title => id;

        public TimeSpan Timeout => timeout ?? TimeSpan.FromSeconds(5);

        public Task<IReadOnlyList<Finding>> RunAsync(CancellationToken cancellationToken) => run(cancellationToken);
    }

    private static Task<IReadOnlyList<Finding>> Ok(string id) =>
        Task.FromResult<IReadOnlyList<Finding>>([new Finding(id, FindingStatus.Pass, "ok")]);

    [Fact]
    public async Task A_failing_check_becomes_an_error_finding_and_the_scan_continues()
    {
        var orchestrator = new DiagnosticOrchestrator(
        [
            new StubCheck("first", _ => Ok("first")),
            new StubCheck("broken", _ => throw new InvalidOperationException("disk exploded ABCDE-FGHIJ-KLMNO-PQRST-VWXY9")),
            new StubCheck("last", _ => Ok("last")),
        ]);

        var findings = await orchestrator.RunAsync();

        Assert.Equal(new[] { "first", "broken", "last" }, findings.Select(f => f.Check));
        var error = findings[1];
        Assert.Equal(FindingStatus.Error, error.Status);
        Assert.DoesNotContain("ABCDE-FGHIJ", error.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hanging_check_is_stopped_at_its_time_limit()
    {
        var orchestrator = new DiagnosticOrchestrator(
        [
            new StubCheck("hang", async ct =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return [];
            }, TimeSpan.FromMilliseconds(100)),
            new StubCheck("after", _ => Ok("after")),
        ]);

        var states = new List<CheckState>();
        var findings = await orchestrator.RunAsync(new SyncProgress(p => states.Add(p.State)));

        Assert.Equal(FindingStatus.Error, findings[0].Status);
        Assert.Contains("time limit", findings[0].Summary, StringComparison.Ordinal);
        Assert.Equal("after", findings[1].Check);
        Assert.Contains(CheckState.TimedOut, states);
    }

    private sealed class SyncProgress(Action<CheckProgress> action) : IProgress<CheckProgress>
    {
        public void Report(CheckProgress value) => action(value);
    }
}

public class ScanReportTests
{
    private static ScanReport Sample()
    {
        Finding[] findings =
        [
            new("storage.health", FindingStatus.Critical, "NVMe critical warning: available spare below threshold", "nvme0n1")
            {
                Evidence = new Dictionary<string, string> { ["criticalWarning"] = "0x01", ["note"] = "key ABCDE-FGHIJ-KLMNO-PQRST-VWXY9" },
                CollectedAt = Fixtures.Now,
            },
            new("hardware.memory", FindingStatus.Info, "16 GB detected") { CollectedAt = Fixtures.Now },
            new("storage.health", FindingStatus.Error, "smartctl is not installed", "sda") { CollectedAt = Fixtures.Now },
        ];
        return new ScanReport(JobNumber.Parse("SC-2026-0142"), "linux-rescue/0.1.0", Fixtures.Now, Fixtures.Now.AddSeconds(42), findings, RecommendationEngine.From(findings));
    }

    [Fact]
    public void Json_follows_the_versioned_contract()
    {
        using var doc = JsonDocument.Parse(ScanJsonWriter.Write(Sample()));
        var root = doc.RootElement;

        Assert.Equal("shiva.rescue.scan/1.0", root.GetProperty("schema").GetString());
        Assert.Equal("SC-2026-0142", root.GetProperty("jobId").GetString());
        Assert.Equal("critical", root.GetProperty("worstStatus").GetString());

        var finding = root.GetProperty("findings")[0];
        Assert.Equal("shiva.rescue.finding/1.0", finding.GetProperty("schema").GetString());
        Assert.Equal("storage.health", finding.GetProperty("check").GetString());
        Assert.Equal("nvme0n1", finding.GetProperty("target").GetString());
        Assert.Equal("critical", finding.GetProperty("status").GetString());
        Assert.Equal("0x01", finding.GetProperty("evidence").GetProperty("criticalWarning").GetString());
        Assert.Equal("2026-11-15T14:32:10+01:00", finding.GetProperty("collectedAt").GetString());
    }

    [Fact]
    public void Json_never_contains_a_full_product_key() =>
        Assert.DoesNotContain("ABCDE-FGHIJ", ScanJsonWriter.Write(Sample()), StringComparison.Ordinal);

    [Fact]
    public void Errors_do_not_count_towards_the_worst_status()
    {
        var report = Sample() with { Findings = [new Finding("x", FindingStatus.Error, "failed"), new Finding("y", FindingStatus.Pass, "ok")] };
        Assert.Equal(FindingStatus.Pass, report.WorstStatus);
    }

    [Fact]
    public void Imaging_a_failing_disk_is_the_first_recommendation()
    {
        var recommendations = Sample().Recommendations;
        Assert.Equal("image-failing-disk", recommendations[0].Id);
        Assert.Equal(SafetyClass.CopyOut, recommendations[0].SafetyClass);
        Assert.Equal("nvme0n1", recommendations[0].Target);
    }
}
