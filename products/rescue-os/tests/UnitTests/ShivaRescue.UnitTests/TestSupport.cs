using System.Text;
using ShivaRescue.Adapters.Linux;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Security;
using ShivaRescue.Domain;

namespace ShivaRescue.UnitTests;

internal static class Fixtures
{
    public static readonly DateTimeOffset Now = new(2026, 11, 15, 14, 32, 10, TimeSpan.FromHours(1));

    public static SerialHasher Hasher { get; } = new("test-key-0123456789abcdef"u8.ToArray());

    public static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    public static RepairJob JobWithConsent(params ConsentScope[] scopes)
    {
        var job = new RepairJob(JobNumber.Create(2026, 1), "CUST-001", Now.AddHours(-1));
        foreach (var scope in scopes)
        {
            job.RecordConsent(new ConsentRecord(scope, "customer", "signed intake form", Now.AddMinutes(-30)));
        }

        return job;
    }

    public static StorageDevice Disk(string name = "nvme0n1", string? serialHash = "hmac:aaaa") =>
        new(name, "/dev/" + name, "SAMPLE SSD", 512_110_190_592, "nvme", "gpt", false, true, serialHash, false, []);
}

/// <summary>Fixed clock for deterministic tests.</summary>
internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>Returns recorded output instead of running real tools, and records every request.</summary>
internal sealed class FakeExecutor : ICommandExecutor
{
    private readonly Dictionary<string, Func<CommandRequest, CommandResult>> _responses = new(StringComparer.Ordinal);

    public List<CommandRequest> Requests { get; } = [];

    public FakeExecutor On(string tool, string lastArgument, string stdout, int exitCode = 0)
    {
        _responses[tool + " " + lastArgument] = r => new CommandResult(r.OperationId, CommandOutcome.Completed, exitCode, stdout, string.Empty, TimeSpan.FromMilliseconds(5));
        return this;
    }

    public FakeExecutor Outcome(string tool, string lastArgument, CommandOutcome outcome, string message)
    {
        _responses[tool + " " + lastArgument] = r => CommandResult.NotRun(r.OperationId, outcome, message);
        return this;
    }

    public Task<CommandResult> ExecuteAsync(CommandRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        var key = request.ToolId + " " + request.Arguments[^1].Value;
        return Task.FromResult(_responses.TryGetValue(key, out var response)
            ? response(request)
            : CommandResult.NotRun(request.OperationId, CommandOutcome.Unavailable, request.ToolId + " is not installed."));
    }
}

/// <summary>A temporary directory laid out like <c>/sys</c> and <c>/proc</c>.</summary>
internal sealed class FakeSystem : IDisposable
{
    public FakeSystem()
    {
        Root = global::System.IO.Directory.CreateTempSubdirectory("shiva-sys-").FullName;
        SysRoot = new SystemRoot(Root);
    }

    public string Root { get; }

    public SystemRoot SysRoot { get; }

    public FakeSystem File(string absolutePath, string content) => File(absolutePath, Encoding.UTF8.GetBytes(content + "\n"));

    public FakeSystem File(string absolutePath, byte[] content)
    {
        var path = Path.Combine(Root, absolutePath.TrimStart('/'));
        global::System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        global::System.IO.File.WriteAllBytes(path, content);
        return this;
    }

    public FakeSystem Dir(string absolutePath)
    {
        global::System.IO.Directory.CreateDirectory(Path.Combine(Root, absolutePath.TrimStart('/')));
        return this;
    }

    public void Dispose() => global::System.IO.Directory.Delete(Root, recursive: true);
}

/// <summary>Device admission with scripted answers; the last answer repeats. Records every check.</summary>
internal sealed class FakeAdmission(params DeviceAdmissionResult[] answers) : IDeviceAdmission
{
    public static DeviceAdmissionResult Ok(string name = "sda", string serial = "S1") =>
        DeviceAdmissionResult.Admit("verified", new DeviceIdentity(name, "8:0", 1000, serial));

    public List<string> Checks { get; } = [];

    public DeviceAdmissionResult Check(string devicePath)
    {
        Checks.Add(devicePath);
        return answers.Length == 0 ? Ok() : answers[Math.Min(Checks.Count - 1, answers.Length - 1)];
    }
}
