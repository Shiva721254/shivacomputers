using ShivaRescue.Domain;

namespace ShivaRescue.Application.Reporting.Pdf;

/// <summary>Language of the customer report. English is the default; Dutch uses the formal "u".</summary>
public enum ReportLanguage
{
    English,
    Dutch,
}

/// <summary>
/// Every customer-facing text of the PDF report, in English and Dutch. The engine's findings are written
/// for technicians in English; this table gives each check, status and recommendation a customer-facing
/// title in both languages, so a Dutch report never shows an untranslated heading.
/// </summary>
public sealed class ReportTexts
{
    private ReportTexts(string code) => Code = code;

    /// <summary>Two-letter code used in file names: <c>en</c> or <c>nl</c>.</summary>
    public string Code { get; }

    public required string Title { get; init; }

    public required string Product { get; init; }

    public required string JobLabel { get; init; }

    public required string CustomerLabel { get; init; }

    public required string DateLabel { get; init; }

    public required string WorkflowLabel { get; init; }

    public required string SystemLabel { get; init; }

    public required string SummaryHeading { get; init; }

    public required string FindingsHeading { get; init; }

    public required string AdviceHeading { get; init; }

    public required string ComponentColumn { get; init; }

    public required string StatusColumn { get; init; }

    public required string DetailColumn { get; init; }

    public required string ReadOnlyStatement { get; init; }

    public required string NotCompletedStatement { get; init; }

    public required string NoAdvice { get; init; }

    public required string NoFindings { get; init; }

    public required string TechnicalNote { get; init; }

    public required string Disclaimer { get; init; }

    public required string PageLabel { get; init; }

    public required string DateFormat { get; init; }

    public required IReadOnlyDictionary<FindingStatus, string> StatusNames { get; init; }

    public required IReadOnlyDictionary<FindingStatus, string> Verdicts { get; init; }

    public required IReadOnlyDictionary<string, string> CheckTitles { get; init; }

    /// <summary>Customer-facing advice per remediation id. Ids not listed are technician-only and stay out of the PDF.</summary>
    public required IReadOnlyDictionary<string, string> Advice { get; init; }

    public static ReportTexts For(ReportLanguage language) => language == ReportLanguage.Dutch ? Dutch : English;

    public string CheckTitle(string check) => CheckTitles.TryGetValue(check, out var title) ? title : check;

    public static readonly ReportTexts English = new("en")
    {
        Title = "Diagnostic report",
        Product = "Shiva Rescue OS",
        JobLabel = "Job number",
        CustomerLabel = "Customer reference",
        DateLabel = "Date",
        WorkflowLabel = "Diagnosis",
        SystemLabel = "Tested with",
        SummaryHeading = "Summary",
        FindingsHeading = "Results per component",
        AdviceHeading = "Our advice",
        ComponentColumn = "Component",
        StatusColumn = "Result",
        DetailColumn = "Details",
        ReadOnlyStatement = "This diagnosis only read information. Nothing on your device was changed.",
        NotCompletedStatement = "Some checks could not be measured or did not run. The results below cover the checks that ran.",
        NoAdvice = "No further action is needed based on these results.",
        NoFindings = "No results were recorded.",
        TechnicalNote = "Details are the technical measurements behind each result.",
        Disclaimer = "Disk health (SMART) and other measurements describe the state at the moment of testing. They are evidence, not a guarantee of future lifetime.",
        PageLabel = "Page {0} of {1}",
        DateFormat = "yyyy-MM-dd HH:mm 'UTC'",
        StatusNames = EnglishStatusNames,
        Verdicts = EnglishVerdicts,
        CheckTitles = EnglishCheckTitles,
        Advice = EnglishAdvice,
    };

    public static readonly ReportTexts Dutch = new("nl")
    {
        Title = "Diagnoserapport",
        Product = "Shiva Rescue OS",
        JobLabel = "Opdrachtnummer",
        CustomerLabel = "Klantreferentie",
        DateLabel = "Datum",
        WorkflowLabel = "Diagnose",
        SystemLabel = "Getest met",
        SummaryHeading = "Samenvatting",
        FindingsHeading = "Resultaten per onderdeel",
        AdviceHeading = "Ons advies",
        ComponentColumn = "Onderdeel",
        StatusColumn = "Resultaat",
        DetailColumn = "Details",
        ReadOnlyStatement = "Bij deze diagnose is alleen informatie gelezen. Er is niets op uw apparaat gewijzigd.",
        NotCompletedStatement = "Sommige controles konden niet worden gemeten of zijn niet uitgevoerd. De resultaten hieronder gaan over de controles die wel zijn uitgevoerd.",
        NoAdvice = "Op basis van deze resultaten is geen verdere actie nodig.",
        NoFindings = "Er zijn geen resultaten vastgelegd.",
        TechnicalNote = "De details zijn de technische metingen achter elk resultaat (in het Engels).",
        Disclaimer = "Schijfgezondheid (SMART) en andere metingen beschrijven de toestand op het moment van testen. Ze zijn een aanwijzing, geen garantie voor de toekomstige levensduur.",
        PageLabel = "Pagina {0} van {1}",
        DateFormat = "dd-MM-yyyy HH:mm 'UTC'",
        StatusNames = DutchStatusNames,
        Verdicts = DutchVerdicts,
        CheckTitles = DutchCheckTitles,
        Advice = DutchAdvice,
    };

    private static Dictionary<FindingStatus, string> EnglishStatusNames => new()
    {
        [FindingStatus.Pass] = "OK",
        [FindingStatus.Info] = "Information",
        [FindingStatus.Detected] = "Detected",
        [FindingStatus.Degraded] = "Worn",
        [FindingStatus.Repair] = "Repair needed",
        [FindingStatus.Critical] = "Critical",
        [FindingStatus.Error] = "Not checked",
    };

    private static Dictionary<FindingStatus, string> DutchStatusNames => new()
    {
        [FindingStatus.Pass] = "In orde",
        [FindingStatus.Info] = "Informatie",
        [FindingStatus.Detected] = "Aangetroffen",
        [FindingStatus.Degraded] = "Versleten",
        [FindingStatus.Repair] = "Reparatie nodig",
        [FindingStatus.Critical] = "Kritiek",
        [FindingStatus.Error] = "Niet gecontroleerd",
    };

    private static Dictionary<FindingStatus, string> EnglishVerdicts => new()
    {
        [FindingStatus.Pass] = "No problems were found in the checks that ran.",
        [FindingStatus.Info] = "No problems were found. Some results are for your information.",
        [FindingStatus.Detected] = "No problems were found. Some components were detected and are listed below.",
        [FindingStatus.Degraded] = "Some components show wear. They still work, but see our advice below.",
        [FindingStatus.Repair] = "A repair is needed. See our advice below.",
        [FindingStatus.Critical] = "A serious problem was found. Protect your data first; see our advice below.",
        [FindingStatus.Error] = "Not every check could be completed, so we cannot confirm that everything is in order.",
    };

    private static Dictionary<FindingStatus, string> DutchVerdicts => new()
    {
        [FindingStatus.Pass] = "Bij de uitgevoerde controles zijn geen problemen gevonden.",
        [FindingStatus.Info] = "Er zijn geen problemen gevonden. Sommige resultaten zijn ter informatie.",
        [FindingStatus.Detected] = "Er zijn geen problemen gevonden. Enkele aangetroffen onderdelen staan hieronder.",
        [FindingStatus.Degraded] = "Sommige onderdelen vertonen slijtage. Ze werken nog, maar lees ons advies hieronder.",
        [FindingStatus.Repair] = "Er is een reparatie nodig. Lees ons advies hieronder.",
        [FindingStatus.Critical] = "Er is een ernstig probleem gevonden. Bescherm eerst uw gegevens; lees ons advies hieronder.",
        [FindingStatus.Error] = "Niet alle controles konden worden voltooid. Wij kunnen dus niet bevestigen dat alles in orde is.",
    };

    private static Dictionary<string, string> EnglishCheckTitles => new(StringComparer.Ordinal)
    {
        ["environment.host"] = "Test environment",
        ["firmware.bootmode"] = "Boot mode",
        ["firmware.secureboot"] = "Secure Boot",
        ["firmware.tpm"] = "TPM security chip",
        ["hardware.battery"] = "Battery",
        ["hardware.cpu"] = "Processor",
        ["hardware.gpu"] = "Graphics",
        ["hardware.memory"] = "Memory",
        ["hardware.system"] = "System",
        ["license.oem"] = "Windows licence key",
        ["storage.bitlocker"] = "BitLocker encryption",
        ["storage.health"] = "Disk health",
        ["storage.inventory"] = "Disks",
        ["storage.write-protection"] = "Write protection",
        ["network.adapters"] = "Network adapters",
        ["network.link"] = "Network connection",
        ["network.address"] = "Network address (DHCP)",
        ["network.dns"] = "Name lookup (DNS)",
        ["network.internet"] = "Internet",
    };

    private static Dictionary<string, string> DutchCheckTitles => new(StringComparer.Ordinal)
    {
        ["environment.host"] = "Testomgeving",
        ["firmware.bootmode"] = "Opstartmodus",
        ["firmware.secureboot"] = "Secure Boot",
        ["firmware.tpm"] = "TPM-beveiligingschip",
        ["hardware.battery"] = "Accu",
        ["hardware.cpu"] = "Processor",
        ["hardware.gpu"] = "Grafische kaart",
        ["hardware.memory"] = "Werkgeheugen",
        ["hardware.system"] = "Systeem",
        ["license.oem"] = "Windows-licentiesleutel",
        ["storage.bitlocker"] = "BitLocker-versleuteling",
        ["storage.health"] = "Schijfgezondheid",
        ["storage.inventory"] = "Schijven",
        ["storage.write-protection"] = "Schrijfbeveiliging",
        ["network.adapters"] = "Netwerkadapters",
        ["network.link"] = "Netwerkverbinding",
        ["network.address"] = "Netwerkadres (DHCP)",
        ["network.dns"] = "Naamomzetting (DNS)",
        ["network.internet"] = "Internet",
    };

    private static Dictionary<string, string> EnglishAdvice => new(StringComparer.Ordinal)
    {
        ["image-failing-disk"] = "A disk is failing. We recommend copying your data to safe storage first, before any repair.",
        ["backup-degraded-disk"] = "A disk shows wear. Make a backup of your data and consider replacing the disk.",
        ["bitlocker-key"] = "Your disk is encrypted with BitLocker. We need your recovery key before any data recovery.",
        ["memory-test"] = "If your computer crashes or freezes, we recommend an extended memory test.",
        ["replace-battery"] = "The battery capacity is low. We recommend a replacement battery.",
    };

    private static Dictionary<string, string> DutchAdvice => new(StringComparer.Ordinal)
    {
        ["image-failing-disk"] = "Een schijf is aan het falen. Wij raden aan eerst uw gegevens veilig te kopiëren, vóór elke reparatie.",
        ["backup-degraded-disk"] = "Een schijf vertoont slijtage. Maak een back-up van uw gegevens en overweeg de schijf te vervangen.",
        ["bitlocker-key"] = "Uw schijf is versleuteld met BitLocker. Voor gegevensherstel hebben wij uw herstelsleutel nodig.",
        ["memory-test"] = "Als uw computer vastloopt of crasht, raden wij een uitgebreide geheugentest aan.",
        ["replace-battery"] = "De accucapaciteit is laag. Wij raden een nieuwe accu aan.",
    };
}
