using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Security;
using ShivaRescue.Domain;
using ShivaRescue.Infrastructure.Audit;
using ShivaRescue.Infrastructure.Commands;

namespace ShivaRescue.UnitTests;

public class ToolManifestTests
{
    private const string Valid = """
        { "schema": "shiva.rescue.tools/1.0", "version": "1", "tools": [
          { "id": "smartctl", "platforms": ["linux"], "executable": "smartctl", "searchPaths": ["/usr/sbin"],
            "safetyClass": "R", "maxTimeoutSeconds": 60, "allowedArguments": ["--json=c", "--all"],
            "devicePattern": "^/dev/(sd[a-z]|nvme[0-9]+n[0-9]+)$" } ] }
        """;

    [Fact]
    public void A_valid_manifest_loads() => Assert.NotNull(ToolManifest.Parse(Valid).Find("smartctl"));

    [Theory]
    [InlineData("\"executable\": \"smartctl\"", "\"executable\": \"/usr/sbin/smartctl\"")]
    [InlineData("\"safetyClass\": \"R\"", "\"safetyClass\": \"X\"")]
    [InlineData("\"^/dev/(sd[a-z]|nvme[0-9]+n[0-9]+)$\"", "\"/dev/.*\"")]
    [InlineData("\"platforms\": [\"linux\"]", "\"platforms\": [\"macos\"]")]
    [InlineData("\"maxTimeoutSeconds\": 60", "\"maxTimeoutSeconds\": 0")]
    public void Unsafe_or_malformed_entries_are_rejected(string original, string replacement) =>
        Assert.Throws<InvalidDataException>(() => ToolManifest.Parse(Valid.Replace(original, replacement, StringComparison.Ordinal)));

    [Fact]
    public void Write_tools_cannot_be_declared_metadata_only() =>
        Assert.Throws<InvalidDataException>(() => ToolManifest.Parse(Valid.Replace("\"safetyClass\": \"R\"", "\"safetyClass\": \"W\", \"metadataOnly\": true", StringComparison.Ordinal)));
}

public class CommandValidatorTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(99)]
    public void Unknown_argument_kinds_cannot_bypass_the_allowlist(int kind) =>
        Assert.NotEmpty(CommandValidator.Validate(Request(null, new CommandArgument((ArgumentKind)kind, "--smart=off")), Smartctl));

    [Theory]
    [InlineData("")]
    [InlineData("\u0000")]
    public void Empty_or_null_character_arguments_are_refused(string value) =>
        Assert.NotEmpty(CommandValidator.Validate(Request(null, CommandArgument.Literal(value)), Smartctl));

    [Fact]
    public void Device_arguments_require_a_target() =>
        Assert.NotEmpty(CommandValidator.Validate(Request(null, CommandArgument.Device("/dev/sda")), Smartctl));

    private static readonly ToolDefinition Smartctl = ToolManifest.Parse("""
        { "schema": "shiva.rescue.tools/1.0", "version": "1", "tools": [
          { "id": "smartctl", "platforms": ["linux"], "executable": "smartctl", "searchPaths": ["/usr/sbin"],
            "safetyClass": "R", "maxTimeoutSeconds": 60, "allowedArguments": ["--json=c", "--all"],
            "devicePattern": "^/dev/(sd[a-z]|nvme[0-9]+n[0-9]+)$" } ] }
        """).Find("smartctl")!;

    private static CommandRequest Request(string? target, params CommandArgument[] args) => new("op", "smartctl", args) { Target = target };

    [Fact]
    public void Allowed_flags_and_a_device_within_scope_pass() =>
        Assert.Empty(CommandValidator.Validate(Request("/dev/nvme0n1", CommandArgument.Flag("--all"), CommandArgument.Device("/dev/nvme0n1")), Smartctl));

    [Fact]
    public void Unknown_flags_are_refused() =>
        Assert.NotEmpty(CommandValidator.Validate(Request(null, CommandArgument.Flag("--smart=off")), Smartctl));

    [Fact]
    public void Devices_must_match_the_pattern() =>
        Assert.NotEmpty(CommandValidator.Validate(Request("/etc/shadow", CommandArgument.Device("/etc/shadow")), Smartctl));

    [Fact]
    public void Devices_must_equal_the_request_target() =>
        Assert.Contains(CommandValidator.Validate(Request("/dev/sda", CommandArgument.Device("/dev/nvme0n1")), Smartctl), e => e.Contains("target scope", StringComparison.Ordinal));

    [Fact]
    public void Control_characters_are_refused() =>
        Assert.NotEmpty(CommandValidator.Validate(Request(null, CommandArgument.Flag("--all\n--smart=off")), Smartctl));
}

public class ProcessCommandExecutorTests
{
    private const string Manifest = """
        { "schema": "shiva.rescue.tools/1.0", "version": "1", "tools": [
          { "id": "smartctl", "platforms": ["linux"], "executable": "smartctl", "searchPaths": ["/nonexistent"],
            "safetyClass": "R", "maxTimeoutSeconds": 60, "allowedArguments": ["--all"], "devicePattern": "^/dev/sd[a-z]$" },
          { "id": "true", "platforms": ["linux"], "executable": "true", "searchPaths": ["/usr/bin", "/bin"],
            "safetyClass": "R", "maxTimeoutSeconds": 5, "allowedArguments": [], "devicePattern": "^/dev/sd[a-z]$" },
          { "id": "dism", "platforms": ["windows", "winpe"], "executable": "dism.exe", "searchPaths": ["C:\\Windows\\System32"],
            "safetyClass": "W", "maxTimeoutSeconds": 600, "allowedArguments": ["/Online"] } ] }
        """;

    private static (ProcessCommandExecutor Executor, MemoryAuditLog Audit) Create(RepairJob? job, IDeviceAdmission? admission = null)
    {
        var scope = new ExecutionScope();
        if (job is not null)
        {
            scope.Begin(job);
        }

        var audit = new MemoryAuditLog();
        return (new ProcessCommandExecutor(ToolManifest.Parse(Manifest), new PermissionService(scope), audit, admission ?? new FakeAdmission(), "linux"), audit);
    }

    private static CommandRequest Smart(string device = "/dev/sda") =>
        new("health", "smartctl", [CommandArgument.Flag("--all"), CommandArgument.Device(device)]) { Target = device };

    [Fact]
    public async Task Tools_outside_the_manifest_are_denied_and_audited()
    {
        var (executor, audit) = Create(Fixtures.JobWithConsent(ConsentScope.Diagnose));
        var result = await executor.ExecuteAsync(new CommandRequest("x", "rm", [CommandArgument.Flag("-rf")]), CancellationToken.None);

        Assert.Equal(CommandOutcome.Denied, result.Outcome);
        Assert.Equal("Denied", Assert.Single(audit.Events).Outcome);
    }

    [Fact]
    public async Task Tools_for_another_platform_are_unsupported()
    {
        var (executor, _) = Create(Fixtures.JobWithConsent(ConsentScope.Diagnose));
        var result = await executor.ExecuteAsync(new CommandRequest("x", "dism", [CommandArgument.Flag("/Online")]), CancellationToken.None);
        Assert.Equal(CommandOutcome.Unsupported, result.Outcome);
    }

    [Fact]
    public async Task Reading_a_disk_without_consent_is_denied_before_anything_runs()
    {
        var (executor, audit) = Create(null);
        var result = await executor.ExecuteAsync(Smart(), CancellationToken.None);

        Assert.Equal(CommandOutcome.Denied, result.Outcome);
        Assert.Contains("needs an active repair job", result.Message, StringComparison.Ordinal);
        Assert.Equal("Read", audit.Events[0].SafetyClass);
    }

    [Fact]
    public async Task A_missing_tool_is_unavailable_not_an_error()
    {
        var (executor, _) = Create(Fixtures.JobWithConsent(ConsentScope.Diagnose));
        var result = await executor.ExecuteAsync(Smart(), CancellationToken.None);
        Assert.Equal(CommandOutcome.Unavailable, result.Outcome);
    }

    [Fact]
    public async Task Invalid_arguments_are_denied_with_the_reason()
    {
        var (executor, _) = Create(Fixtures.JobWithConsent(ConsentScope.Diagnose));
        var result = await executor.ExecuteAsync(Smart("/dev/nvme0n1"), CancellationToken.None);
        Assert.Equal(CommandOutcome.Denied, result.Outcome);
        Assert.Contains("device pattern", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_device_that_is_not_admitted_is_denied_before_the_tool_is_looked_up()
    {
        var admission = new FakeAdmission(DeviceAdmissionResult.Refuse("sda is writable: the read-only guard failed or did not run."));
        var (executor, audit) = Create(Fixtures.JobWithConsent(ConsentScope.Diagnose), admission);

        var result = await executor.ExecuteAsync(Smart(), CancellationToken.None);

        Assert.Equal(CommandOutcome.Denied, result.Outcome);
        Assert.Contains("read-only guard", result.Message, StringComparison.Ordinal);
        Assert.Equal("Denied", Assert.Single(audit.Events).Outcome);
    }

    [Fact]
    public async Task A_device_whose_identity_changes_during_the_run_is_denied()
    {
        var admission = new FakeAdmission(FakeAdmission.Ok(serial: "S1"), FakeAdmission.Ok(serial: "OTHER"));
        var (executor, _) = Create(Fixtures.JobWithConsent(ConsentScope.Diagnose), admission);

        var first = await executor.ExecuteAsync(Smart(), CancellationToken.None);
        var second = await executor.ExecuteAsync(Smart(), CancellationToken.None);

        Assert.Equal(CommandOutcome.Unavailable, first.Outcome);
        Assert.Equal(CommandOutcome.Denied, second.Outcome);
        Assert.Contains("identity changed", second.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_result_is_discarded_when_the_device_changes_while_the_command_runs()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var admission = new FakeAdmission(FakeAdmission.Ok(serial: "S1"), FakeAdmission.Ok(serial: "SWAPPED"));
        var (executor, _) = Create(Fixtures.JobWithConsent(ConsentScope.Diagnose), admission);

        var result = await executor.ExecuteAsync(new CommandRequest("x", "true", [CommandArgument.Device("/dev/sda")]) { Target = "/dev/sda" }, CancellationToken.None);

        Assert.Equal(CommandOutcome.Denied, result.Outcome);
        Assert.StartsWith("Result discarded", result.Message, StringComparison.Ordinal);
        Assert.Equal(2, admission.Checks.Count);
    }

    [Fact]
    public async Task Commands_without_a_device_target_skip_device_admission()
    {
        var admission = new FakeAdmission(DeviceAdmissionResult.Refuse("never"));
        var (executor, _) = Create(Fixtures.JobWithConsent(ConsentScope.Diagnose), admission);

        await executor.ExecuteAsync(new CommandRequest("x", "dism", [CommandArgument.Flag("/Online")]), CancellationToken.None);

        Assert.Empty(admission.Checks);
    }
}

public class AuditLogTests
{
    [Fact]
    public void Audit_lines_are_redacted_even_if_the_caller_forgot()
    {
        var line = JsonLinesAuditLog.Serialize(new AuditEvent(Fixtures.Now, "command", "op") { Detail = "key ABCDE-FGHIJ-KLMNO-PQRST-VWXY9" });
        Assert.DoesNotContain("ABCDE-FGHIJ", line, StringComparison.Ordinal);
        Assert.Contains("\"kind\":\"command\"", line, StringComparison.Ordinal);
    }
}
