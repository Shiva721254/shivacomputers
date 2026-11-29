using ShivaRescue.Application.Security;
using ShivaRescue.Domain;

namespace ShivaRescue.UnitTests;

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

public class PermissionServiceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("/dev/disk/by-id/lookalike")]
    public void Approved_write_still_requires_the_exact_nonempty_target(string? target)
    {
        var job = ApprovedWriteJob();
        Assert.False(Service(job).Authorize(Bcdboot, SafetyClass.Write, target, "fix-bcd").Allowed);
        Assert.True(Service(job).Authorize(Bcdboot, SafetyClass.Write, "/dev/nvme0n1", "fix-bcd").Allowed);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(99)]
    public void Unknown_safety_classes_never_authorize_metadata(int value)
    {
        Assert.False(Service(null).Authorize(Lsblk, (SafetyClass)value, null, null).Allowed);
        var unknown = Lsblk with { SafetyClass = (SafetyClass)value };
        Assert.False(Service(null).Authorize(unknown, SafetyClass.Read, null, null).Allowed);
    }

    private static RepairJob ApprovedWriteJob()
    {
        var job = Fixtures.JobWithConsent(ConsentScope.Diagnose);
        job.Advance(Fixtures.Now);
        job.Advance(Fixtures.Now);
        job.PlanAction(new PlannedAction("fix-bcd", "RepairBootConfiguration", SafetyClass.Write, "/dev/nvme0n1", "Rebuild boot files"));
        job.RecordApproval(new Approval("fix-bcd", "customer", "signature", Fixtures.Now.AddMinutes(-1)));
        return job;
    }

    private static readonly ToolPermissionProfile Lsblk = new("lsblk", SafetyClass.Read, MetadataOnly: true);
    private static readonly ToolPermissionProfile Smartctl = new("smartctl", SafetyClass.Read, MetadataOnly: false);
    private static readonly ToolPermissionProfile Bcdboot = new("bcdboot", SafetyClass.Write, MetadataOnly: false);

    private static PermissionService Service(RepairJob? job)
    {
        var scope = new ExecutionScope();
        if (job is not null)
        {
            scope.Begin(job);
        }

        return new PermissionService(scope, new FixedTime(Fixtures.Now));
    }

    [Fact]
    public void Metadata_tools_may_run_without_a_job() =>
        Assert.True(Service(null).Authorize(Lsblk, SafetyClass.Read, null, null).Allowed);

    [Fact]
    public void Tools_that_read_customer_data_need_a_job() =>
        Assert.False(Service(null).Authorize(Smartctl, SafetyClass.Read, "/dev/nvme0n1", null).Allowed);

    [Fact]
    public void Read_only_tools_need_valid_consent()
    {
        Assert.False(Service(Fixtures.JobWithConsent()).Authorize(Smartctl, SafetyClass.Read, "/dev/nvme0n1", null).Allowed);
        Assert.True(Service(Fixtures.JobWithConsent(ConsentScope.Diagnose)).Authorize(Smartctl, SafetyClass.Read, "/dev/nvme0n1", null).Allowed);
    }

    [Fact]
    public void A_caller_cannot_downgrade_a_writing_tool_to_read_only()
    {
        var decision = Service(Fixtures.JobWithConsent(ConsentScope.Diagnose)).Authorize(Bcdboot, SafetyClass.Read, "/dev/nvme0n1", null);
        Assert.False(decision.Allowed);
        Assert.Contains("approved planned action", decision.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_need_an_approved_action_for_exactly_that_target()
    {
        var job = Fixtures.JobWithConsent(ConsentScope.Diagnose);
        job.Advance(Fixtures.Now);
        job.Advance(Fixtures.Now);
        job.PlanAction(new PlannedAction("fix-bcd", "RepairBootConfiguration", SafetyClass.Write, "/dev/nvme0n1", "Rebuild boot files"));
        var service = Service(job);

        Assert.Contains("approval", service.Authorize(Bcdboot, SafetyClass.Write, "/dev/nvme0n1", "fix-bcd").Reason, StringComparison.Ordinal);

        job.RecordApproval(new Approval("fix-bcd", "customer", "signature", Fixtures.Now.AddMinutes(-1)));
        Assert.True(service.Authorize(Bcdboot, SafetyClass.Write, "/dev/nvme0n1", "fix-bcd").Allowed);
        Assert.Contains("outside the approved scope", service.Authorize(Bcdboot, SafetyClass.Write, "/dev/sda", "fix-bcd").Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void An_action_approved_for_a_lower_class_cannot_run_a_higher_class_tool()
    {
        var job = Fixtures.JobWithConsent(ConsentScope.Diagnose);
        job.Advance(Fixtures.Now);
        job.Advance(Fixtures.Now);
        job.PlanAction(new PlannedAction("inspect", "CheckBootConfiguration", SafetyClass.Read, "/dev/nvme0n1", "Inspect"));
        job.RecordApproval(new Approval("inspect", "customer", "signature", Fixtures.Now.AddMinutes(-1)));

        Assert.False(Service(job).Authorize(Bcdboot, SafetyClass.Write, "/dev/nvme0n1", "inspect").Allowed);
    }
}
