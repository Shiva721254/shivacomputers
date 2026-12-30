using System.Collections.ObjectModel;
using System.Globalization;
using ShivaRescue.App.Localization;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Backup;
using ShivaRescue.Application.Reporting.Pdf;
using ShivaRescue.Application.Security;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;
using ShivaRescue.Hosting;

namespace ShivaRescue.App.ViewModels;

/// <summary>The three screens of a job: intake (consent), running (progress) and results (findings, PDF).</summary>
public enum Screen
{
    Intake,
    Running,
    Results,
}

/// <summary>One workflow step on the progress screen.</summary>
public sealed class StepItem(int index, string action, string status) : ObservableObject
{
    private string _status = status;

    public string Label { get; } = $"{index}. {action}";

    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }
}

/// <summary>One saved job on the intake screen.</summary>
public sealed record RecentJobItem(JobNumber Job, string CustomerReference, string Label, string Result);

/// <summary>One finding on the results screen, in the technician's chosen language.</summary>
public sealed record FindingItem(string Title, string? Target, FindingStatus Status, string StatusName, string Summary);

/// <summary>
/// The technician workflow on screen. It holds no engine logic: intake input becomes a
/// <see cref="DiagnosticJobRequest"/>, and everything else is the shared <see cref="ITechnicianService"/>.
/// </summary>
public sealed class MainWindowViewModel : ObservableObject, IDisposable
{
    private const int RecentJobLimit = 8;

    public static readonly IReadOnlyList<string> ConsentMethods = ["signed-intake-form", "verbal-in-shop", "e-mail-confirmation"];

    private readonly ITechnicianService? _service;
    private UiText _text = UiText.English;
    private Screen _screen = Screen.Intake;
    private string _jobNumber = string.Empty;
    private string _customer = string.Empty;
    private string? _consentMethod = ConsentMethods[0];
    private bool _consentConfirmed;
    private string? _message;
    private string? _savedFile;
    private CancellationTokenSource? _cancel;
    private DiagnosticJobResult? _result;
    private RecentJobItem? _selectedRecentJob;
    private IReadOnlyList<JobSummary> _recentJobs = [];

    /// <param name="service">The engine door; null when the host could not be built (see <paramref name="startupError"/>).</param>
    /// <param name="startupError">Shown instead of the intake form, for example "needs administrator rights".</param>
    public MainWindowViewModel(
        ITechnicianService? service,
        string? startupError = null,
        IReadOnlyBackupEngine? backupEngine = null)
    {
        _service = service;
        _message = startupError;
        Backup = new BackupPanelViewModel(
            backupEngine ?? new ReadOnlyBackupEngine(),
            () => Text,
            () => (JobNumber.Trim(), _result is not null || ConsentConfirmed));
        StartCommand = new RelayCommand(() => _ = StartAsync(), () => CanStart);
        CancelCommand = new RelayCommand(() => _cancel?.Cancel());
        SaveDutchPdfCommand = new RelayCommand(() => SavePdf(ReportLanguage.Dutch), () => _result is not null);
        SaveEnglishPdfCommand = new RelayCommand(() => SavePdf(ReportLanguage.English), () => _result is not null);
        NewJobCommand = new RelayCommand(NewJob);
        SwitchLanguageCommand = new RelayCommand(SwitchLanguage);
        LoadRecentJobs();
    }

    public BackupPanelViewModel Backup { get; }

    public RelayCommand StartCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand SaveDutchPdfCommand { get; }

    public RelayCommand SaveEnglishPdfCommand { get; }

    public RelayCommand NewJobCommand { get; }

    public RelayCommand SwitchLanguageCommand { get; }

    public ObservableCollection<StepItem> Steps { get; } = [];

    public ObservableCollection<FindingItem> Findings { get; } = [];

    public ObservableCollection<string> NextSteps { get; } = [];

    /// <summary>Saved jobs from the job database, most recent first.</summary>
    public ObservableCollection<RecentJobItem> RecentJobs { get; } = [];

    public bool HasRecentJobs => RecentJobs.Count > 0;

    public bool ShowRecentJobs => IsIntake && HasRecentJobs;

    /// <summary>Choosing a saved job fills in its number and customer, so a second diagnosis joins the same job.</summary>
    public RecentJobItem? SelectedRecentJob
    {
        get => _selectedRecentJob;
        set
        {
            if (Set(ref _selectedRecentJob, value) && value is not null)
            {
                JobNumber = value.Job.Value;
                Customer = value.CustomerReference;
            }
        }
    }

    public UiText Text
    {
        get => _text;
        private set => Set(ref _text, value);
    }

    public Screen Screen
    {
        get => _screen;
        private set
        {
            if (Set(ref _screen, value))
            {
                Raise(nameof(IsIntake));
                Raise(nameof(IsRunning));
                Raise(nameof(IsResults));
                Raise(nameof(ShowRecentJobs));
            }
        }
    }

    public bool IsIntake => Screen == Screen.Intake;

    public bool IsRunning => Screen == Screen.Running;

    public bool IsResults => Screen == Screen.Results;

    public bool CanStart => _service is not null && Screen == Screen.Intake;

    public string JobNumber
    {
        get => _jobNumber;
        set => Set(ref _jobNumber, value);
    }

    public string Customer
    {
        get => _customer;
        set => Set(ref _customer, value);
    }

    public string? ConsentMethod
    {
        get => _consentMethod;
        set => Set(ref _consentMethod, value);
    }

    public bool ConsentConfirmed
    {
        get => _consentConfirmed;
        set => Set(ref _consentConfirmed, value);
    }

    /// <summary>Validation or error text; null hides it.</summary>
    public string? Message
    {
        get => _message;
        private set
        {
            Set(ref _message, value);
            Raise(nameof(HasMessage));
        }
    }

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    public string? SavedFile
    {
        get => _savedFile;
        private set => Set(ref _savedFile, value);
    }

    /// <summary>
    /// What the headline speaks for: the worst real problem, or "not every check could be completed" when a check
    /// could not run. Never "no problems" about something that was not checked (same rule as the customer PDF).
    /// </summary>
    public FindingStatus? HeadlineStatus => _result?.Report switch
    {
        null => null,
        { WorstStatus: >= FindingStatus.Degraded } report => report.WorstStatus,
        var report => CustomerReportPdf.HeadlineStatus(report),
    };

    public string Verdict => HeadlineStatus is { } status ? Text.Report.Verdicts[status] : string.Empty;

    public TechnicianHostInfo? Host => _service?.Info;

    public string HostBanner => Host switch
    {
        null => string.Empty,
        { HasAdapters: false } => Text.HostUnsupported,
        { EnforcesReadOnlyDisks: true } => Text.HostRescue,
        _ => Text.HostDevelopment,
    };

    public bool HostIsSafe => Host is { EnforcesReadOnlyDisks: true };

    public IReadOnlyList<string> HostWarnings =>
    [
        .. Host is { IsPrivileged: false } ? [Text.NotAdministrator] : Array.Empty<string>(),
        .. Host is { DevelopmentKey: true } ? [Text.DevelopmentKey] : Array.Empty<string>(),
    ];

    public string VersionLabel => Host is null ? string.Empty : $"v{Host.Version}";

    public void Dispose() => _cancel?.Dispose();

    /// <summary>Validates intake, then runs the read-only diagnosis through the shared service.</summary>
    public async Task StartAsync()
    {
        if (_service is null || BuildRequest() is not { } request)
        {
            return;
        }

        BeginRun();
        try
        {
            ShowResults(await _service.RunDiagnosticsAsync(request, new Progress<StepProgress>(OnStep), _cancel!.Token));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Message = $"{Text.ErrorCouldNotRun}: {Redactor.Scrub(ex.Message)}";
            Screen = Screen.Intake;
        }
    }

    /// <summary>Turns the intake form into a request, or shows what is missing and returns null.</summary>
    public DiagnosticJobRequest? BuildRequest()
    {
        Message = Validate();
        if (Message is not null)
        {
            return null;
        }

        var customer = string.IsNullOrWhiteSpace(Customer) ? "walk-in" : Customer.Trim();
        return new DiagnosticJobRequest(Domain.JobNumber.Parse(JobNumber.Trim()), customer, ConsentMethod!);
    }

    private string? Validate()
    {
        if (!Domain.JobNumber.TryParse(JobNumber.Trim(), out _))
        {
            return Text.ErrorInvalidJob;
        }

        if (string.IsNullOrWhiteSpace(ConsentMethod))
        {
            return Text.ErrorNoConsentMethod;
        }

        return ConsentConfirmed ? null : Text.ErrorNoConsent;
    }

    private void BeginRun()
    {
        _cancel?.Dispose();
        _cancel = new CancellationTokenSource();
        Steps.Clear();
        Screen = Screen.Running;
        StartCommand.NotifyCanExecuteChanged();
    }

    private void OnStep(StepProgress progress)
    {
        while (Steps.Count < progress.Index)
        {
            Steps.Add(new StepItem(Steps.Count + 1, progress.Action, Text.StepWaiting));
        }

        Steps[progress.Index - 1].Status = progress.Result is null
            ? Text.StepRunning
            : progress.Result.Outcome.ToString().ToLowerInvariant();
    }

    private void LoadRecentJobs()
    {
        _recentJobs = _service?.RecentJobs(RecentJobLimit) ?? [];
        RefreshRecentJobTexts();
    }

    private void RefreshRecentJobTexts()
    {
        RecentJobs.Clear();
        foreach (var job in _recentJobs)
        {
            var result = job.LastHeadline is { } status ? Text.Report.StatusNames[status] : "-";
            RecentJobs.Add(new RecentJobItem(job.Job, job.CustomerReference, $"{job.Job.Value} · {job.CustomerReference}", string.Create(CultureInfo.InvariantCulture, $"{result} · {job.UpdatedAt.ToUniversalTime():yyyy-MM-dd HH:mm} UTC")));
        }

        Raise(nameof(HasRecentJobs));
        Raise(nameof(ShowRecentJobs));
    }

    private void ShowResults(DiagnosticJobResult result)
    {
        _result = result;
        SavedFile = result.JsonReportPath;
        RefreshResultTexts();
        Screen = Screen.Results;
        SaveDutchPdfCommand.NotifyCanExecuteChanged();
        SaveEnglishPdfCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Rebuilds findings and next steps in the current language.</summary>
    private void RefreshResultTexts()
    {
        Findings.Clear();
        NextSteps.Clear();
        foreach (var finding in _result?.Report.Run.Findings ?? [])
        {
            Findings.Add(ToItem(finding));
        }

        foreach (var step in _result?.Report.Run.Remediation ?? [])
        {
            NextSteps.Add(Redactor.Scrub(step.Text));
        }

        Raise(nameof(Verdict));
        Raise(nameof(HeadlineStatus));
    }

    private FindingItem ToItem(Finding finding) => new(
        Text.Report.CheckTitle(finding.Check),
        finding.Target is null ? null : Redactor.Scrub(finding.Target),
        finding.Status,
        Text.Report.StatusNames[finding.Status],
        Redactor.Scrub(finding.Summary));

    private void SavePdf(ReportLanguage language)
    {
        if (_service is null || _result is null)
        {
            return;
        }

        try
        {
            SavedFile = _service.SavePdf(_result, language);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Message = Redactor.Scrub(ex.Message);
        }
    }

    private void NewJob()
    {
        _result = null;
        JobNumber = string.Empty;
        Customer = string.Empty;
        ConsentConfirmed = false;
        Message = null;
        SavedFile = null;
        Steps.Clear();
        Backup.Reset();
        RefreshResultTexts();
        SelectedRecentJob = null;
        LoadRecentJobs();
        Screen = Screen.Intake;
        StartCommand.NotifyCanExecuteChanged();
    }

    private void SwitchLanguage()
    {
        Text = UiText.For(Text.Language == ReportLanguage.Dutch ? ReportLanguage.English : ReportLanguage.Dutch);
        RefreshResultTexts();
        RefreshRecentJobTexts();
        Raise(nameof(HostBanner));
        Raise(nameof(HostWarnings));
    }
}
