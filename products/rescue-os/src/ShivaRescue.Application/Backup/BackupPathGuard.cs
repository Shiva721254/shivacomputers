namespace ShivaRescue.Application.Backup;

/// <summary>
/// Enforces non-negotiable disk-safety boundaries for Rescue OS backups:
/// destination must never overlap the customer source tree, and symlinks are never followed.
/// </summary>
public static class BackupPathGuard
{
    public static (string SourceRoot, string DestRoot) EnsureIsolated(string sourceRoot, string destinationRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationRoot);
        var src = NormalizeRoot(sourceRoot);
        var dst = NormalizeRoot(destinationRoot);
        if (!Directory.Exists(src))
            throw new DirectoryNotFoundException("Customer source directory does not exist.");
        if (IsSameOrNested(src, dst) || IsSameOrNested(dst, src))
            throw new InvalidOperationException("Destination path must not overlap the customer source disk.");
        return (src, dst);
    }

    public static bool IsReparsePoint(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    public static string SafeDestinationFile(string destRoot, string relativePath)
    {
        var full = Path.GetFullPath(Path.Combine(destRoot, relativePath));
        if (!IsSameOrNested(destRoot, full))
            throw new InvalidOperationException("Resolved backup destination escaped the destination root.");
        return full;
    }

    private static string NormalizeRoot(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static bool IsSameOrNested(string parent, string candidate)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(parent, candidate, comparison)) return true;
        return candidate.StartsWith(parent + Path.DirectorySeparatorChar, comparison);
    }
}
