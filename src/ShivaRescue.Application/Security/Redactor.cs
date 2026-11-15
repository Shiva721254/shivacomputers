using System.Text.RegularExpressions;

namespace ShivaRescue.Application.Security;

/// <summary>
/// Removes secrets before anything is logged, shown or exported. Product keys keep their last five
/// characters (enough to match against a sticker or invoice); BitLocker recovery keys are removed entirely.
/// </summary>
public static partial class Redactor
{
    /// <summary>Masks a Windows product key: <c>XXXXX-XXXXX-XXXXX-XXXXX-ABCDE</c> → <c>*****-*****-*****-*****-ABCDE</c>.</summary>
    public static string MaskProductKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var trimmed = key.Trim();
        return ProductKey().IsMatch(trimmed) ? "*****-*****-*****-*****-" + trimmed[^5..] : "[invalid key]";
    }

    /// <summary>Replaces every product key and BitLocker recovery key inside free text.</summary>
    public static string Scrub(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = RecoveryKeyInText().Replace(text, "[BitLocker recovery key removed]");
        return ProductKeyInText().Replace(result, m => MaskProductKey(m.Value));
    }

    public static bool IsProductKey(string? value) => value is not null && ProductKey().IsMatch(value.Trim());

    [GeneratedRegex(@"^[A-Z0-9]{5}(-[A-Z0-9]{5}){4}$", RegexOptions.CultureInvariant)]
    private static partial Regex ProductKey();

    [GeneratedRegex(@"(?<![A-Z0-9])[A-Z0-9]{5}(-[A-Z0-9]{5}){4}(?![A-Z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex ProductKeyInText();

    // 48 digits in eight groups of six.
    [GeneratedRegex(@"(?<!\d)\d{6}(-\d{6}){7}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex RecoveryKeyInText();
}
