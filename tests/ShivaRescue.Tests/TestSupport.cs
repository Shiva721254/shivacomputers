using System.Text;
using ShivaRescue.Core;
using ShivaRescue.Linux;

namespace ShivaRescue.Tests;

internal static class Fixtures
{
    public static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    public static SerialHasher Hasher { get; } = new("test-key-0123456789abcdef"u8.ToArray());

    public static readonly DateTimeOffset Now = new(2026, 11, 15, 14, 32, 10, TimeSpan.FromHours(1));
}

/// <summary>Returns recorded output instead of running real tools, and records every call.</summary>
internal sealed class FakeRunner : ICommandRunner
{
    private readonly Dictionary<string, Func<CommandResult>> _responses = new(StringComparer.Ordinal);

    public List<string> Calls { get; } = [];

    public FakeRunner On(string tool, string lastArgument, string stdout, int exitCode = 0)
    {
        _responses[tool + " " + lastArgument] = () => new CommandResult(exitCode, stdout, string.Empty, TimeSpan.FromMilliseconds(5));
        return this;
    }

    public FakeRunner Throws(string tool, string lastArgument, Exception exception)
    {
        _responses[tool + " " + lastArgument] = () => throw exception;
        return this;
    }

    public Task<CommandResult> RunAsync(string tool, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var key = tool + " " + arguments[^1];
        Calls.Add(tool + " " + string.Join(' ', arguments));
        return _responses.TryGetValue(key, out var response)
            ? Task.FromResult(response())
            : Task.FromResult(CommandResult.NotFound(tool));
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
