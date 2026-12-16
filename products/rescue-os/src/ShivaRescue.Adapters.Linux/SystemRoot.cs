namespace ShivaRescue.Adapters.Linux;

public enum ReadOutcome
{
    Ok,
    Missing,
    AccessDenied,
}

/// <summary>
/// Read-only access to <c>/sys</c>, <c>/proc</c> and similar paths, relative to a root directory.
/// In production the root is <c>/</c>; tests point it at a folder with recorded files.
/// This class deliberately has no write methods.
/// </summary>
public sealed class SystemRoot
{
    public SystemRoot(string root = "/")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.GetFullPath(root);
    }

    public string Root { get; }

    public string Resolve(string absolutePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(absolutePath);
        var full = Path.GetFullPath(Path.Combine(Root, absolutePath.TrimStart('/')));
        // Compare with the platform's separator, so the check also works when tests run on Windows.
        var prefix = Root.EndsWith(Path.DirectorySeparatorChar) ? Root : Root + Path.DirectorySeparatorChar;
        if (full != Root && !full.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new ArgumentException($"Path escapes the system root: {absolutePath}", nameof(absolutePath));
        }

        return full;
    }

    public bool Exists(string absolutePath)
    {
        var path = Resolve(absolutePath);
        return File.Exists(path) || Directory.Exists(path);
    }

    /// <summary>Returns the trimmed file content, or null when the file is missing, unreadable or empty.</summary>
    public string? ReadText(string absolutePath)
    {
        var outcome = TryReadBytes(absolutePath, out var bytes);
        if (outcome != ReadOutcome.Ok)
        {
            return null;
        }

        var text = System.Text.Encoding.UTF8.GetString(bytes).Trim().Trim('\0');
        return text.Length == 0 ? null : text;
    }

    public long? ReadLong(string absolutePath) =>
        long.TryParse(ReadText(absolutePath), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    public ReadOutcome TryReadBytes(string absolutePath, out byte[] bytes)
    {
        bytes = [];
        var path = Resolve(absolutePath);
        try
        {
            if (!File.Exists(path))
            {
                return ReadOutcome.Missing;
            }

            bytes = ReadToEnd(path);
            return ReadOutcome.Ok;
        }
        catch (UnauthorizedAccessException)
        {
            return ReadOutcome.AccessDenied;
        }
        catch (IOException)
        {
            return ReadOutcome.Missing;
        }
    }

    /// <summary>
    /// Reads until end of file without trusting the reported length. sysfs reports 4096 bytes for every attribute
    /// but returns fewer, which makes <see cref="File.ReadAllBytes(string)"/> throw <see cref="EndOfStreamException"/>.
    /// </summary>
    private static byte[] ReadToEnd(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, bufferSize: 1);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    public IReadOnlyList<string> ListDirectories(string absolutePath)
    {
        var path = Resolve(absolutePath);
        if (!Directory.Exists(path))
        {
            return [];
        }

        // sysfs entries are often symlinks to directories; include both, sorted for stable output.
        return [.. Directory.EnumerateFileSystemEntries(path)
            .Where(Directory.Exists)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Order(StringComparer.Ordinal)];
    }
}
