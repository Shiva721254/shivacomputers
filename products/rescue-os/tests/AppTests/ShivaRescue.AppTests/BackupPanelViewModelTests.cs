using ShivaRescue.App.Localization;
using ShivaRescue.App.ViewModels;

namespace ShivaRescue.AppTests;

public sealed class BackupPanelViewModelTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"shiva-backup-ui-{Guid.NewGuid():N}");
    private readonly FakeTechnicianService _service = new();
    private readonly MainWindowViewModel _vm;

    public BackupPanelViewModelTests()
    {
        Directory.CreateDirectory(_tempRoot);
        _vm = new MainWindowViewModel(_service);
    }

    public void Dispose()
    {
        _vm.Dispose();
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_paths_are_refused_with_localized_error()
    {
        await StartValidJobAsync();

        await _vm.Backup.StartBackupAsync(TestContext.Current.CancellationToken);

        Assert.True(_vm.Backup.IsError);
        Assert.Equal(UiText.English.BackupErrorPaths, _vm.Backup.StatusMessage);
        Assert.False(_vm.Backup.HasManifest);
    }

    [Fact]
    public async Task Valid_backup_copies_read_only_and_reports_manifest()
    {
        var (src, dst) = CreateIsolatedFolders();
        await StartValidJobAsync();
        _vm.Backup.SourcePath = src;
        _vm.Backup.DestinationPath = dst;

        await _vm.Backup.StartBackupAsync(TestContext.Current.CancellationToken);

        Assert.False(_vm.Backup.IsError);
        Assert.True(_vm.Backup.HasManifest);
        Assert.True(File.Exists(_vm.Backup.ManifestPath));
        Assert.Contains("1 files", _vm.Backup.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Destination_inside_customer_source_is_rejected()
    {
        var (src, _) = CreateIsolatedFolders();
        await StartValidJobAsync();
        _vm.Backup.SourcePath = src;
        _vm.Backup.DestinationPath = Path.Combine(src, "unsafe-backup");

        await _vm.Backup.StartBackupAsync(TestContext.Current.CancellationToken);

        Assert.True(_vm.Backup.IsError);
        Assert.False(_vm.Backup.HasManifest);
        Assert.True(_vm.Backup.HasStatus);
    }

    [Fact]
    public async Task New_job_clears_backup_paths_and_status()
    {
        var (src, dst) = CreateIsolatedFolders();
        await StartValidJobAsync();
        _vm.Backup.SourcePath = src;
        _vm.Backup.DestinationPath = dst;
        await _vm.Backup.StartBackupAsync(TestContext.Current.CancellationToken);

        _vm.NewJobCommand.Execute(null);

        Assert.Equal(string.Empty, _vm.Backup.SourcePath);
        Assert.Equal(string.Empty, _vm.Backup.DestinationPath);
        Assert.False(_vm.Backup.HasManifest);
        Assert.False(_vm.Backup.HasStatus);
    }

    private async Task StartValidJobAsync()
    {
        _vm.JobNumber = "SC-2026-0142";
        _vm.Customer = "CUST-001";
        _vm.ConsentConfirmed = true;
        await _vm.StartAsync();
    }

    private (string Src, string Dst) CreateIsolatedFolders()
    {
        var src = Path.Combine(_tempRoot, "customer");
        var dst = Path.Combine(_tempRoot, "backup");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "notes.txt"), "customer data");
        return (src, dst);
    }
}
