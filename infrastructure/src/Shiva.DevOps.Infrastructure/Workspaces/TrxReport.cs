using System.Xml;
using System.Xml.Linq;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure.Workspaces;

/// <summary>
/// Reads Visual Studio TRX test reports (written by VSTest and Microsoft.Testing.Platform). The XML is untrusted data:
/// DTDs are refused, the size is bounded and only counters and failing test names are taken.
/// </summary>
internal static class TrxReport
{
    public const long MaxBytes = 20 * 1024 * 1024;
    private static readonly XNamespace Ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";

    public static TestSummary? Combine(IEnumerable<string> files)
    {
        var parts = files.Select(Read).Where(p => p is not null).Cast<TestSummary>().ToList();
        if (parts.Count == 0)
        {
            return null;
        }

        var failing = parts.SelectMany(p => p.FailingTests).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(TestSummary.MaxFailingNames).ToList();
        return new TestSummary(parts.Sum(p => p.Total), parts.Sum(p => p.Passed), parts.Sum(p => p.Failed), parts.Sum(p => p.Skipped), failing);
    }

    public static TestSummary? Read(string file)
    {
        if (new FileInfo(file).Length > MaxBytes)
        {
            return null;
        }

        try
        {
            using var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var doc = XDocument.Load(reader);
            var counters = doc.Descendants(Ns + "Counters").FirstOrDefault();
            if (counters is null)
            {
                return null;
            }

            var failing = doc.Descendants(Ns + "UnitTestResult")
                .Where(r => (string?)r.Attribute("outcome") is "Failed" or "Error" or "Timeout")
                .Select(r => Truncate((string?)r.Attribute("testName") ?? "?"))
                .ToList();
            int N(string name) => int.TryParse((string?)counters.Attribute(name), out var v) && v >= 0 ? v : 0;
            var failed = N("failed") + N("error") + N("timeout") + N("aborted");
            return new TestSummary(N("total"), N("passed"), failed, Math.Max(0, N("total") - N("executed")) + N("notExecuted"), failing);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static string Truncate(string name) => name.Length <= TestSummary.MaxNameLength ? name : name[..TestSummary.MaxNameLength];
}
