namespace ShivaUsbCreator.Core.Services;

public static class Sha256SumsParser
{
    private const int Sha256HexLength = 64;

    public static IReadOnlyDictionary<string, string> Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (string rawLine in content.Split('\n'))
        {
            if (TryParseLine(rawLine, out string fileName, out string hash))
            {
                entries[fileName] = hash;
            }
        }

        return entries;
    }

    private static bool TryParseLine(string rawLine, out string fileName, out string hash)
    {
        fileName = string.Empty;
        hash = string.Empty;
        string line = rawLine.Trim();
        if (line.Length <= Sha256HexLength || line.StartsWith('#'))
        {
            return false;
        }

        string candidateHash = line[..Sha256HexLength];
        if (!IsHex(candidateHash))
        {
            return false;
        }

        string remainder = line[Sha256HexLength..].TrimStart(' ', '\t', '*');
        if (string.IsNullOrWhiteSpace(remainder))
        {
            return false;
        }

        fileName = Path.GetFileName(remainder);
        hash = candidateHash.ToLowerInvariant();
        return true;
    }

    private static bool IsHex(string value)
    {
        foreach (char c in value)
        {
            if (!Uri.IsHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}
