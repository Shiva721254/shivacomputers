using Avalonia.Controls;

namespace ShivaRescue.App.Views;

/// <summary>Desktop window; all content is in <see cref="MainView"/> so kiosk mode can show it without a window.</summary>
public sealed partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();
}
