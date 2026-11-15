using System.Globalization;
using System.Text.RegularExpressions;

namespace ShivaRescue.Domain;

/// <summary>Repair job number in the form <c>SC-YYYY-NNNN</c>, for example <c>SC-2026-0142</c>.</summary>
public readonly partial record struct JobNumber
{
    private JobNumber(string value) => Value = value;

    public string Value { get; }

    public static JobNumber Parse(string value)
    {
        if (!TryParse(value, out var number))
        {
            throw new FormatException($"Job number must look like SC-2026-0142, got '{value}'.");
        }

        return number;
    }

    public static bool TryParse(string? value, out JobNumber number)
    {
        number = default;
        if (value is null || !Pattern().IsMatch(value))
        {
            return false;
        }

        number = new JobNumber(value);
        return true;
    }

    /// <summary>Creates a job number for a given year and sequence (1–9999).</summary>
    public static JobNumber Create(int year, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 2000);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, 2999);
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sequence, 9999);
        return new JobNumber(string.Create(CultureInfo.InvariantCulture, $"SC-{year:D4}-{sequence:D4}"));
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"^SC-2\d{3}-\d{4}$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
