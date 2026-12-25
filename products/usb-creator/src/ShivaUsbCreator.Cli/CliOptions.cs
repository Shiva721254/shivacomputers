namespace ShivaUsbCreator.Cli;

internal sealed record CliOptions(
    string Command,
    string? IsoPath,
    int? DiskNumber,
    string? Sha256SumsPath,
    string? ToolsDirectory,
    string Language)
{
    public static CliOptions Parse(string[] args)
    {
        string command = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
        string? iso = ReadOption(args, "--iso");
        string? diskText = ReadOption(args, "--disk");
        int? disk = int.TryParse(diskText, out int parsedDisk) ? parsedDisk : null;
        string? sums = ReadOption(args, "--sums");
        string? tools = ReadOption(args, "--tools");
        string lang = ReadOption(args, "--lang") ?? "en";
        return new CliOptions(command, iso, disk, sums, tools, lang);
    }

    private static string? ReadOption(string[] args, string flag)
    {
        for (int i = 1; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
