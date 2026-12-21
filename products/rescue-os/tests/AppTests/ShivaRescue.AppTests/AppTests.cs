using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using ShivaRescue.App.Localization;
using ShivaRescue.App.ViewModels;
using ShivaRescue.App.Views;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Reporting.Pdf;
using ShivaRescue.Domain;

namespace ShivaRescue.AppTests;

/// <summary>The app may reach the engine only through ShivaRescue.Hosting's ITechnicianService.</summary>
public class AppArchitectureTests
{
    [Fact]
    public void The_app_uses_no_infrastructure_or_adapters_directly()
    {
        var references = typeof(MainWindowViewModel).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("ShivaRescue.", StringComparison.Ordinal));

        Assert.All(references, r => Assert.Contains(r, new[] { "ShivaRescue.Application", "ShivaRescue.Domain", "ShivaRescue.Hosting" }));
    }

    [Fact]
    public void English_and_dutch_ui_texts_are_all_filled_in()
    {
        var properties = typeof(UiText).GetProperties().Where(p => p.PropertyType == typeof(string));
        foreach (var property in properties)
        {
            Assert.False(string.IsNullOrWhiteSpace((string?)property.GetValue(UiText.English)), property.Name);
            Assert.False(string.IsNullOrWhiteSpace((string?)property.GetValue(UiText.Dutch)), property.Name);
        }
    }
}

public sealed class MainWindowViewModelTests : IDisposable
{
    private readonly FakeTechnicianService _service = new();
    private readonly MainWindowViewModel _vm;

    public MainWindowViewModelTests() => _vm = new MainWindowViewModel(_service);

    public void Dispose() => _vm.Dispose();

    [Fact]
    public async Task An_invalid_job_number_is_refused_and_nothing_runs()
    {
        _vm.JobNumber = "2026-142";
        _vm.ConsentConfirmed = true;

        await _vm.StartAsync();

        Assert.Equal(UiText.English.ErrorInvalidJob, _vm.Message);
        Assert.Empty(_service.Requests);
        Assert.True(_vm.IsIntake);
    }

    [Fact]
    public async Task Without_confirmed_consent_nothing_runs()
    {
        _vm.JobNumber = "SC-2026-0142";

        await _vm.StartAsync();

        Assert.Equal(UiText.English.ErrorNoConsent, _vm.Message);
        Assert.Empty(_service.Requests);
    }

    [Fact]
    public async Task A_valid_intake_runs_through_the_service_and_shows_results()
    {
        await StartValidJob();

        var request = Assert.Single(_service.Requests);
        Assert.Equal("SC-2026-0142", request.Job.Value);
        Assert.Equal("signed-intake-form", request.ConsentMethod);
        Assert.Equal("CUST-001", request.Customer);
        Assert.True(_vm.IsResults);
        Assert.Equal(FindingStatus.Critical, _vm.HeadlineStatus);
        Assert.Equal(4, _vm.Findings.Count);
        Assert.Equal("Disk health", _vm.Findings[0].Title);
        Assert.Single(_vm.NextSteps);
    }

    [Fact]
    public async Task Switching_to_dutch_translates_results_and_saves_a_dutch_pdf()
    {
        await StartValidJob();

        _vm.SwitchLanguageCommand.Execute(null);
        _vm.SaveDutchPdfCommand.Execute(null);

        Assert.Equal("Schijfgezondheid", _vm.Findings[0].Title);
        Assert.Equal("Kritiek", _vm.Findings[0].StatusName);
        Assert.Equal([ReportLanguage.Dutch], _service.SavedPdfs);
        Assert.EndsWith("-nl.pdf", _vm.SavedFile, StringComparison.Ordinal);
    }

    [Fact]
    public async Task New_job_clears_the_previous_customer()
    {
        await StartValidJob();

        _vm.NewJobCommand.Execute(null);

        Assert.True(_vm.IsIntake);
        Assert.Empty(_vm.Findings);
        Assert.False(_vm.ConsentConfirmed);
        Assert.Equal(string.Empty, _vm.JobNumber);
        Assert.False(_vm.SaveDutchPdfCommand.CanExecute(null));
    }

    [Fact]
    public async Task When_no_disk_could_be_checked_the_screen_does_not_say_no_problems()
    {
        Finding[] findings =
        [
            new("hardware.cpu", FindingStatus.Pass, "Intel Core i5"),
            new("storage.health", FindingStatus.Error, "Health data not available: the read-only guard refused sda", "sda"),
        ];
        using var vm = new MainWindowViewModel(new FakeTechnicianService(findings: findings)) { JobNumber = "SC-2026-0142", ConsentConfirmed = true };

        await vm.StartAsync();

        Assert.Equal(FindingStatus.Error, vm.HeadlineStatus);
        Assert.Equal(UiText.English.Report.Verdicts[FindingStatus.Error], vm.Verdict);
    }

    [Fact]
    public void Choosing_a_saved_job_fills_in_its_number_and_customer()
    {
        var service = new FakeTechnicianService();
        var at = new DateTimeOffset(2026, 12, 14, 9, 30, 0, TimeSpan.Zero);
        service.Jobs.Add(new JobSummary(Domain.JobNumber.Parse("SC-2026-0142"), "CUST-001", JobStage.Diagnose, at, at, 1, "full-diagnostics", "completed", FindingStatus.Critical));
        using var vm = new MainWindowViewModel(service);

        vm.SelectedRecentJob = Assert.Single(vm.RecentJobs);

        Assert.True(vm.ShowRecentJobs);
        Assert.Equal(("SC-2026-0142", "CUST-001"), (vm.JobNumber, vm.Customer));
        Assert.Equal("Critical · 2026-12-14 09:30 UTC", vm.RecentJobs[0].Result);
        vm.SwitchLanguageCommand.Execute(null);
        Assert.StartsWith("Kritiek", vm.RecentJobs[0].Result, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_saved_jobs_the_list_is_hidden()
    {
        using var vm = new MainWindowViewModel(new FakeTechnicianService());
        Assert.False(vm.ShowRecentJobs);
    }

    [Fact]
    public void A_host_that_could_not_start_shows_why_and_cannot_start_a_job()
    {
        using var vm = new MainWindowViewModel(null, UiText.English.NeedsAdministrator);

        Assert.True(vm.HasMessage);
        Assert.False(vm.StartCommand.CanExecute(null));
    }

    private async Task StartValidJob()
    {
        _vm.JobNumber = " SC-2026-0142 ";
        _vm.Customer = "CUST-001";
        _vm.ConsentConfirmed = true;
        await _vm.StartAsync();
    }
}

/// <summary>Renders the real window without a display. Set SHIVA_SCREENSHOT_DIR to keep PNGs of each screen.</summary>
public class HeadlessRenderingTests
{
    [AvaloniaFact]
    public async Task Every_screen_renders_with_its_texts()
    {
        var service = new FakeTechnicianService(reportProgress: true);
        var at = new DateTimeOffset(2026, 12, 13, 15, 5, 0, TimeSpan.Zero);
        service.Jobs.Add(new JobSummary(Domain.JobNumber.Parse("SC-2026-0141"), "CUST-007", JobStage.Diagnose, at, at, 2, "full-diagnostics", "completed", FindingStatus.Degraded));
        using var vm = new MainWindowViewModel(service);
        var window = new MainWindow { DataContext = vm, Width = 1100, Height = 820 };
        window.Show();

        AssertShows(window, "New diagnostic job");
        AssertShows(window, "Recent jobs");
        Capture(window, "1-intake-en");

        vm.JobNumber = "SC-2026-0142";
        vm.Customer = "CUST-001";
        vm.ConsentConfirmed = true;
        await vm.StartAsync();
        AssertShows(window, "Diagnosis result");
        Capture(window, "2-results-en");

        vm.SwitchLanguageCommand.Execute(null);
        vm.SaveDutchPdfCommand.Execute(null);
        AssertShows(window, "Schijfgezondheid");
        Capture(window, "3-results-nl");
        window.Close();
    }

    private static void AssertShows(Window window, string text)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var texts = window.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text);
        Assert.Contains(text, texts);
    }

    private static void Capture(Window window, string name)
    {
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("SHIVA_SCREENSHOT_DIR") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            frame.Save(Path.Combine(directory, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }
}
