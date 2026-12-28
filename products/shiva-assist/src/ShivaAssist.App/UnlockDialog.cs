using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShivaAssist.Core.Licensing;
using ShivaAssist.Core.Localization;

namespace ShivaAssist.App;

/// <summary>Guides customers to unlock extra Recovery repairs via online Mollie iDEAL checkout or an unlock code.</summary>
public sealed class UnlockDialog : Window
{
    private readonly IServiceEntitlement entitlement;
    private readonly TextCatalog catalog;
    private readonly TextBox codeInput = new() { Margin = new Thickness(0, 8, 0, 4), Padding = new Thickness(6) };
    private readonly TextBlock errorLabel = new() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };

    public UnlockDialog(IServiceEntitlement entitlement, TextCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(entitlement);
        ArgumentNullException.ThrowIfNull(catalog);
        this.entitlement = entitlement;
        this.catalog = catalog;
        ConfigureWindow();
        Content = BuildContent();
    }

    public static bool TryUnlock(IServiceEntitlement entitlement, TextCatalog catalog)
    {
        var dialog = new UnlockDialog(entitlement, catalog) { Owner = Application.Current?.MainWindow };
        return dialog.ShowDialog() == true;
    }

    private void ConfigureWindow()
    {
        Title = T("Unlock extra repairs");
        Width = 480;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = new FontFamily("Segoe UI");
    }

    private StackPanel BuildContent()
    {
        var root = new StackPanel { Margin = new Thickness(20) };
        root.Children.Add(new TextBlock
        {
            Text = T("This extra repair is part of Shiva Assist Recovery. Basic repairs and undo are always free. Pay online with iDEAL to receive an unlock code, then paste it below."),
            TextWrapping = TextWrapping.Wrap,
        });
        root.Children.Add(codeInput);
        root.Children.Add(errorLabel);
        root.Children.Add(BuildButtons());
        return root;
    }

    private StackPanel BuildButtons()
    {
        var pay = new Button { Content = T("Pay online with iDEAL"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 12, 8, 0) };
        pay.Click += (_, _) => OpenCheckout();
        var unlock = new Button { Content = T("Unlock"), IsDefault = true, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 12, 8, 0) };
        unlock.Click += (_, _) => TryActivate();
        var cancel = new Button { Content = T("Cancel"), IsCancel = true, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 12, 0, 0) };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        bar.Children.Add(pay);
        bar.Children.Add(unlock);
        bar.Children.Add(cancel);
        return bar;
    }

    private void OpenCheckout()
    {
        var uri = CheckoutLinkBuilder.BuildUnlockUri(catalog.Language.Code, ServiceTier.Recovery);
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    private void TryActivate()
    {
        var result = entitlement.TryActivate(codeInput.Text);
        if (result.IsValid)
        {
            DialogResult = true;
            return;
        }
        errorLabel.Text = ErrorText(result.Failure);
        errorLabel.Visibility = Visibility.Visible;
    }

    private string ErrorText(UnlockFailureReason reason) => reason switch
    {
        UnlockFailureReason.Empty => T("Enter your unlock code first."),
        UnlockFailureReason.Expired => T("This unlock code has expired."),
        _ => T("This unlock code is not valid. Check the code and try again."),
    };

    private string T(string text) => catalog.Translate(text);
}
