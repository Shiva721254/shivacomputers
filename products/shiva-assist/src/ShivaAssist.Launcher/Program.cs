using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ShivaAssist.Launcher;

internal static class Program
{
    private static bool IsDutch => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "nl";

    [STAThread]
    private static int Main()
    {
        var app = new Application();
        return app.Run(new LauncherWindow());
    }

    internal static string T(string en, string nl) => IsDutch ? nl : en;
}

internal sealed class LauncherWindow : Window
{
    private readonly TextBlock statusLabel = new TextBlock { FontSize = 14, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar progressBar = new ProgressBar { Height = 12, Minimum = 0, Maximum = 100, Foreground = new SolidColorBrush(Color.FromRgb(31, 95, 59)) };

    public LauncherWindow()
    {
        Title = "Shiva Assist";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Color.FromRgb(251, 247, 238));
        FontFamily = new FontFamily("Segoe UI");
        Content = BuildLayout();
        ContentRendered += OnShown;
    }

    private StackPanel BuildLayout()
    {
        var root = new StackPanel { Margin = new Thickness(24) };
        root.Children.Add(new TextBlock { Text = "Shiva Assist", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(38, 53, 69)), Margin = new Thickness(0, 0, 0, 6) });
        statusLabel.Text = Program.T("Connecting to Shiva Computers…", "Verbinding maken met Shiva Computers…");
        root.Children.Add(statusLabel);
        root.Children.Add(progressBar);
        return root;
    }

    private async void OnShown(object sender, EventArgs e)
    {
        ContentRendered -= OnShown;
        using var cts = new CancellationTokenSource();
        Closed += (_, _) => cts.Cancel();
        try
        {
            var exe = await UpdateEngine.EnsureLatestAsync(Report, cts.Token);
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            Close();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Shiva Assist", MessageBoxButton.OK, MessageBoxImage.Error);
            Close();
        }
    }

    private void Report(string text, int percent) => Dispatcher.Invoke(() =>
    {
        statusLabel.Text = text;
        progressBar.Value = percent;
    });
}
