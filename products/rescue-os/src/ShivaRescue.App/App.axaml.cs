using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ShivaRescue.App.ViewModels;
using ShivaRescue.App.Views;
using ShivaRescue.Hosting;

namespace ShivaRescue.App;

/// <summary>Builds the shared engine door once and shows the main window.</summary>
public sealed class App : Avalonia.Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // No lifetime (headless UI tests): the test creates its own window and view model.
        switch (ApplicationLifetime)
        {
            case IClassicDesktopStyleApplicationLifetime desktop:
                desktop.MainWindow = new MainWindow { DataContext = CreateViewModel() };
                break;
            case ISingleViewApplicationLifetime singleView: // --drm on the live USB: full screen, no window
                singleView.MainView = new MainView { DataContext = CreateViewModel() };
                break;
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>A host that cannot start (no root, no configuration) still opens, with the reason on screen.</summary>
    private static MainWindowViewModel CreateViewModel()
    {
        try
        {
            return new MainWindowViewModel(TechnicianService.Create());
        }
        catch (UnauthorizedAccessException)
        {
            return new MainWindowViewModel(null, Localization.UiText.English.NeedsAdministrator);
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or InvalidDataException or IOException)
        {
            return new MainWindowViewModel(null, ex.Message);
        }
    }
}
