using System.Globalization;
using ShivaRescue.App.Localization;
using ShivaRescue.Application.Backup;
using ShivaRescue.Application.Security;

namespace ShivaRescue.App.ViewModels;

/// <summary>
/// Consent-gated read-only customer data backup panel on the technician Results screen.
/// Delegates all file I/O and SHA-256 verification to <see cref="IReadOnlyBackupEngine"/>.
/// </summary>
public sealed class BackupPanelViewModel : ObservableObject
{
    private readonly IReadOnlyBackupEngine _engine;
    private readonly Func<UiText> _textProvider;
    private readonly Func<(string JobNumber, bool ConsentRecorded)> _contextProvider;
    private string _sourcePath = string.Empty;
    private string _destinationPath = string.Empty;
    private bool _isRunning;
    private bool _isError;
    private string? _statusMessage;
    private string? _manifestPath;

    public BackupPanelViewModel(
        IReadOnlyBackupEngine engine,
        Func<UiText> textProvider,
        Func<(string JobNumber, bool ConsentRecorded)> contextProvider)
    {
        _engine = engine;
        _textProvider = textProvider;
        _contextProvider = contextProvider;
        StartBackupCommand = new RelayCommand(() => _ = StartBackupAsync(), () => !IsRunning);
    }

    public RelayCommand StartBackupCommand { get; }

    public string SourcePath
    {
        get => _sourcePath;
        set => Set(ref _sourcePath, value);
    }

    public string DestinationPath
    {
        get => _destinationPath;
        set => Set(ref _destinationPath, value);
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (Set(ref _isRunning, value))
            {
                StartBackupCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool IsError
    {
        get => _isError;
        private set => Set(ref _isError, value);
    }

    public string? StatusMessage
    {
        get => _statusMessage;
        private set
        {
            Set(ref _statusMessage, value);
            Raise(nameof(HasStatus));
        }
    }

    public bool HasStatus => !string.IsNullOrEmpty(StatusMessage);

    public string? ManifestPath
    {
        get => _manifestPath;
        private set
        {
            Set(ref _manifestPath, value);
            Raise(nameof(HasManifest));
        }
    }

    public bool HasManifest => !string.IsNullOrEmpty(ManifestPath);

    /// <summary>Validates paths and executes a strictly read-only, SHA-256 verified backup.</summary>
    public async Task StartBackupAsync(CancellationToken ct = default)
    {
        var text = _textProvider();
        if (string.IsNullOrWhiteSpace(SourcePath) || string.IsNullOrWhiteSpace(DestinationPath))
        {
            SetFailure(text.BackupErrorPaths);
            return;
        }

        await ExecuteBackupAsync(text, ct);
    }

    /// <summary>Clears previous customer paths and status when starting a new job.</summary>
    public void Reset()
    {
        SourcePath = string.Empty;
        DestinationPath = string.Empty;
        IsError = false;
        StatusMessage = null;
        ManifestPath = null;
    }

    private async Task ExecuteBackupAsync(UiText text, CancellationToken ct)
    {
        var (jobNumber, consentRecorded) = _contextProvider();
        var request = new BackupRequest(jobNumber, SourcePath.Trim(), DestinationPath.Trim(), consentRecorded);
        BeginRun(text);
        try
        {
            var result = await Task.Run(() => _engine.CopyVerifiedAsync(request, ct), ct);
            ApplyResult(result, text);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            SetFailure(Redactor.Scrub(ex.Message));
        }
        finally
        {
            IsRunning = false;
        }
    }

    private void BeginRun(UiText text)
    {
        IsRunning = true;
        IsError = false;
        ManifestPath = null;
        StatusMessage = text.BackupRunning;
    }

    private void ApplyResult(BackupResult result, UiText text)
    {
        if (!result.Succeeded || result.Manifest is null)
        {
            SetFailure(Redactor.Scrub(result.Error ?? text.ErrorCouldNotRun));
            return;
        }

        IsError = false;
        ManifestPath = result.ManifestPath;
        StatusMessage = string.Format(
            CultureInfo.InvariantCulture,
            text.BackupSuccessFormat,
            result.Manifest.FilesCopied,
            result.Manifest.TotalBytesCopied);
    }

    private void SetFailure(string message)
    {
        IsError = true;
        ManifestPath = null;
        StatusMessage = message;
    }
}
