using ShivaRescue.Application.Reporting.Pdf;

namespace ShivaRescue.App.Localization;

/// <summary>
/// Every text of the technician app in English and Dutch (formal "u"). Status names and check titles come from
/// <see cref="ReportTexts"/>, so the screen and the customer PDF always use the same words.
/// </summary>
public sealed class UiText
{
    public required ReportLanguage Language { get; init; }

    public required string WindowTitle { get; init; }

    public required string SwitchLanguage { get; init; }

    public required string IntakeHeading { get; init; }

    public required string IntakeHelp { get; init; }

    public required string JobNumber { get; init; }

    public required string JobNumberHint { get; init; }

    public required string Customer { get; init; }

    public required string CustomerHint { get; init; }

    public required string ConsentMethod { get; init; }

    public required string ConsentConfirm { get; init; }

    public required string Start { get; init; }

    public required string RunningHeading { get; init; }

    public required string Cancel { get; init; }

    public required string ResultsHeading { get; init; }

    public required string FindingsHeading { get; init; }

    public required string NextStepsHeading { get; init; }

    public required string SavePdfDutch { get; init; }

    public required string SavePdfEnglish { get; init; }

    public required string NewJob { get; init; }

    public required string Saved { get; init; }

    public required string ErrorInvalidJob { get; init; }

    public required string ErrorNoConsent { get; init; }

    public required string ErrorNoConsentMethod { get; init; }

    public required string ErrorCouldNotRun { get; init; }

    public required string HostRescue { get; init; }

    public required string HostDevelopment { get; init; }

    public required string HostUnsupported { get; init; }

    public required string NotAdministrator { get; init; }

    public required string DevelopmentKey { get; init; }

    public required string NeedsAdministrator { get; init; }

    public required string RecentJobsHeading { get; init; }

    public required string RecentJobsHelp { get; init; }

    public required string NoRecentJobs { get; init; }

    public required string StepWaiting { get; init; }

    public required string StepRunning { get; init; }

    public required string BackupHeading { get; init; }

    public required string BackupHelp { get; init; }

    public required string BackupSourceLabel { get; init; }

    public required string BackupSourceHint { get; init; }

    public required string BackupDestinationLabel { get; init; }

    public required string BackupDestinationHint { get; init; }

    public required string BackupStart { get; init; }

    public required string BackupRunning { get; init; }

    public required string BackupErrorPaths { get; init; }

    public required string BackupSuccessFormat { get; init; }

    public required string BackupManifestLabel { get; init; }

    public ReportTexts Report => ReportTexts.For(Language);

    public static UiText For(ReportLanguage language) => language == ReportLanguage.Dutch ? Dutch : English;

    public static readonly UiText English = new()
    {
        Language = ReportLanguage.English,
        WindowTitle = "Shiva Rescue OS · Technician",
        SwitchLanguage = "Nederlands",
        IntakeHeading = "New diagnostic job",
        IntakeHelp = "The diagnosis only reads from the customer's device. It starts after you record the job and the customer's consent.",
        JobNumber = "Job number",
        JobNumberHint = "SC-2026-0142",
        Customer = "Customer reference",
        CustomerHint = "CUST-001 (no names or e-mail addresses)",
        ConsentMethod = "How was consent given?",
        ConsentConfirm = "The customer agreed to a read-only diagnosis of this device.",
        Start = "Start diagnosis",
        RunningHeading = "Diagnosis running",
        Cancel = "Cancel",
        ResultsHeading = "Diagnosis result",
        FindingsHeading = "Findings",
        NextStepsHeading = "Next steps for the technician",
        SavePdfDutch = "Save customer PDF (Dutch)",
        SavePdfEnglish = "Save customer PDF (English)",
        NewJob = "New job",
        Saved = "Saved",
        ErrorInvalidJob = "Enter a job number like SC-2026-0142.",
        ErrorNoConsent = "Confirm the customer's consent before starting.",
        ErrorNoConsentMethod = "Choose how consent was given.",
        ErrorCouldNotRun = "The diagnosis could not run",
        HostRescue = "Rescue system · customer disks are admitted only when write-protected",
        HostDevelopment = "Development computer · disks are NOT write-protected; do not test customer disks here",
        HostUnsupported = "This computer has no diagnostic adapters · every check will report Unsupported",
        NotAdministrator = "Not running as administrator: disk health and the licence key check are limited.",
        DevelopmentKey = "Development serial-hash key in use. Install /etc/shiva-rescue/hash.key for production.",
        NeedsAdministrator = "Shiva Rescue needs administrator rights. Start it with sudo.",
        RecentJobsHeading = "Recent jobs",
        RecentJobsHelp = "Choose a job to examine the same customer's device again. Every run is saved in the job database.",
        NoRecentJobs = "No jobs saved yet.",
        StepWaiting = "waiting",
        StepRunning = "running…",
        BackupHeading = "Read-only data backup",
        BackupHelp = "Copy customer files read-only onto a separate technician backup drive. Every file is verified with SHA-256 read-back; the customer disk is never modified.",
        BackupSourceLabel = "Customer source folder (read-only)",
        BackupSourceHint = "/mnt/customer/Users",
        BackupDestinationLabel = "Technician backup folder (separate drive)",
        BackupDestinationHint = "/mnt/backup/SC-2026-0142",
        BackupStart = "Start verified read-only backup",
        BackupRunning = "Copying files and verifying SHA-256 checksums…",
        BackupErrorPaths = "Enter both the customer source folder and the separate technician backup folder.",
        BackupSuccessFormat = "Verified backup complete: {0} files ({1} bytes).",
        BackupManifestLabel = "Manifest",
    };

    public static readonly UiText Dutch = new()
    {
        Language = ReportLanguage.Dutch,
        WindowTitle = "Shiva Rescue OS · Technicus",
        SwitchLanguage = "English",
        IntakeHeading = "Nieuwe diagnoseopdracht",
        IntakeHelp = "De diagnose leest alleen van het apparaat van de klant. Ze start nadat u de opdracht en de toestemming van de klant hebt vastgelegd.",
        JobNumber = "Opdrachtnummer",
        JobNumberHint = "SC-2026-0142",
        Customer = "Klantreferentie",
        CustomerHint = "CUST-001 (geen namen of e-mailadressen)",
        ConsentMethod = "Hoe is toestemming gegeven?",
        ConsentConfirm = "De klant gaat akkoord met een alleen-lezen diagnose van dit apparaat.",
        Start = "Diagnose starten",
        RunningHeading = "Diagnose loopt",
        Cancel = "Annuleren",
        ResultsHeading = "Resultaat van de diagnose",
        FindingsHeading = "Bevindingen",
        NextStepsHeading = "Volgende stappen voor de technicus",
        SavePdfDutch = "Klant-pdf opslaan (Nederlands)",
        SavePdfEnglish = "Klant-pdf opslaan (Engels)",
        NewJob = "Nieuwe opdracht",
        Saved = "Opgeslagen",
        ErrorInvalidJob = "Vul een opdrachtnummer in zoals SC-2026-0142.",
        ErrorNoConsent = "Bevestig eerst de toestemming van de klant.",
        ErrorNoConsentMethod = "Kies hoe de toestemming is gegeven.",
        ErrorCouldNotRun = "De diagnose kon niet worden uitgevoerd",
        HostRescue = "Rescue-systeem · klantschijven worden alleen toegelaten als ze schrijfbeveiligd zijn",
        HostDevelopment = "Ontwikkelcomputer · schijven zijn NIET schrijfbeveiligd; test hier geen klantschijven",
        HostUnsupported = "Deze computer heeft geen diagnose-adapters · elke controle meldt Niet ondersteund",
        NotAdministrator = "Niet gestart als beheerder: schijfgezondheid en de licentiecontrole zijn beperkt.",
        DevelopmentKey = "De ontwikkelsleutel voor serienummers is in gebruik. Installeer /etc/shiva-rescue/hash.key voor productie.",
        NeedsAdministrator = "Shiva Rescue heeft beheerdersrechten nodig. Start het met sudo.",
        RecentJobsHeading = "Recente opdrachten",
        RecentJobsHelp = "Kies een opdracht om het apparaat van dezelfde klant opnieuw te onderzoeken. Elke diagnose wordt opgeslagen in de opdrachtendatabase.",
        NoRecentJobs = "Nog geen opdrachten opgeslagen.",
        StepWaiting = "wacht",
        StepRunning = "bezig…",
        BackupHeading = "Alleen-lezen gegevensback-up",
        BackupHelp = "Kopieer klantbestanden alleen-lezen naar een aparte back-upschijf van de technicus. Elk bestand wordt gecontroleerd met SHA-256; de klantschijf wordt nooit gewijzigd.",
        BackupSourceLabel = "Bronmap van klant (alleen-lezen)",
        BackupSourceHint = "/mnt/customer/Users",
        BackupDestinationLabel = "Back-upmap van technicus (aparte schijf)",
        BackupDestinationHint = "/mnt/backup/SC-2026-0142",
        BackupStart = "Geverifieerde alleen-lezen back-up starten",
        BackupRunning = "Bestanden kopiëren en SHA-256-controlesommen verifiëren…",
        BackupErrorPaths = "Vul zowel de bronmap van de klant als de aparte back-upmap van de technicus in.",
        BackupSuccessFormat = "Geverifieerde back-up voltooid: {0} bestanden ({1} bytes).",
        BackupManifestLabel = "Manifest",
    };
}
