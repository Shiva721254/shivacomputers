using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShivaAssist.Core.Licensing;
using ShivaAssist.Core.Localization;

namespace ShivaAssist.App;

/// <summary>Lets customers pay directly from Shiva Assist (iDEAL / Debit / Credit Card) with automatic unlock, or paste a code.</summary>
public sealed class UnlockDialog : Window
{
    private const string ApiBase = "https://assist.shivacomputers.nl/api/v1/unlock";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly IServiceEntitlement entitlement;
    private readonly TextCatalog catalog;
    private readonly ComboBox planBox = new() { Margin = new Thickness(0, 8, 0, 6), Padding = new Thickness(6) };
    private readonly TextBox codeInput = new() { Margin = new Thickness(0, 6, 0, 4), Padding = new Thickness(6) };
    private readonly TextBlock statusLabel = new() { Foreground = Brushes.DarkSlateGray, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private bool paymentInProgress;

    public UnlockDialog(IServiceEntitlement entitlement, TextCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(entitlement);
        ArgumentNullException.ThrowIfNull(catalog);
        this.entitlement = entitlement;
        this.catalog = catalog;
        ConfigureWindow();
        PopulatePlans();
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
        Width = 500;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = new FontFamily("Segoe UI");
    }

    private void PopulatePlans()
    {
        planBox.Items.Add(new ComboBoxItem { Tag = "onetime", Content = T("One-time Recovery — €19,00 (30 days)"), IsSelected = true });
        planBox.Items.Add(new ComboBoxItem { Tag = "monthly", Content = T("Monthly Care — €4,95 / month (31 days)") });
        planBox.Items.Add(new ComboBoxItem { Tag = "yearly", Content = T("Yearly Care — €39,00 / year (365 days · best value)") });
    }

    private StackPanel BuildContent()
    {
        var root = new StackPanel { Margin = new Thickness(20) };
        root.Children.Add(new TextBlock { Text = T("Basic repairs and undo are always free. Choose a plan to pay directly via Mollie (iDEAL, Visa, Mastercard, Debit & Credit Card). Shiva Assist unlocks automatically once paid."), TextWrapping = TextWrapping.Wrap });
        root.Children.Add(planBox);
        root.Children.Add(new TextBlock { Text = T("Or paste an existing unlock code:"), Margin = new Thickness(0, 8, 0, 0), Foreground = Brushes.DimGray });
        root.Children.Add(codeInput);
        root.Children.Add(statusLabel);
        root.Children.Add(BuildButtons());
        return root;
    }

    private StackPanel BuildButtons()
    {
        var pay = new Button { Content = T("Pay now (iDEAL / Card)"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 12, 8, 0) };
        pay.Click += async (_, _) => await StartDirectPaymentAsync();
        var unlock = new Button { Content = T("Unlock"), IsDefault = true, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 12, 8, 0) };
        unlock.Click += (_, _) => TryActivate();
        var cancel = new Button { Content = T("Cancel"), IsCancel = true, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 12, 0, 0) };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        bar.Children.Add(pay);
        bar.Children.Add(unlock);
        bar.Children.Add(cancel);
        return bar;
    }

    private async Task StartDirectPaymentAsync()
    {
        if (paymentInProgress) return;
        paymentInProgress = true;
        using var cts = new CancellationTokenSource();
        EventHandler onClosed = (_, _) => cts.Cancel();
        Closed += onClosed;
        var plan = (planBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "onetime";
        var lang = catalog.Language.Code == "nl" ? "nl" : "en";
        ShowStatus(T("Opening secure Mollie checkout…"), Brushes.DarkSlateGray);
        try
        {
            using var res = await Http.PostAsync(new Uri($"{ApiBase}/start?plan={plan}&lang={lang}"), null, cts.Token);
            res.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(cts.Token));
            var orderId = doc.RootElement.GetProperty("orderId").GetString() ?? string.Empty;
            OpenSafeCheckout(doc.RootElement.GetProperty("checkoutUrl").GetString() ?? string.Empty);
            ShowStatus(T("Waiting for payment confirmation… Shiva Assist will unlock automatically."), Brushes.DarkSlateGray);
            await PollUntilPaidAsync(orderId, cts.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            ShowStatus(T("Could not start online checkout. Check your internet connection and try again."), Brushes.Firebrick);
        }
        finally
        {
            Closed -= onClosed;
            paymentInProgress = false;
        }
    }

    private async Task PollUntilPaidAsync(string orderId, CancellationToken ct)
    {
        for (var i = 0; i < 100 && !ct.IsCancellationRequested; i++)
        {
            await Task.Delay(TimeSpan.FromSeconds(3), ct);
            using var res = await Http.GetAsync(new Uri($"{ApiBase}/status/{Uri.EscapeDataString(orderId)}"), ct);
            if (!res.IsSuccessStatusCode) continue;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("token", out var tok) && tok.ValueKind == JsonValueKind.String
                && entitlement.TryActivate(tok.GetString()).IsValid)
            {
                DialogResult = true;
                return;
            }
        }
    }

    private static void OpenSafeCheckout(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    private void TryActivate()
    {
        var result = entitlement.TryActivate(codeInput.Text);
        if (result.IsValid) { DialogResult = true; return; }
        ShowStatus(ErrorText(result.Failure), Brushes.Firebrick);
    }

    private void ShowStatus(string message, Brush color)
    {
        statusLabel.Text = message;
        statusLabel.Foreground = color;
        statusLabel.Visibility = Visibility.Visible;
    }

    private string ErrorText(UnlockFailureReason reason) => reason switch
    {
        UnlockFailureReason.Empty => T("Enter your unlock code first."),
        UnlockFailureReason.Expired => T("This unlock code has expired."),
        _ => T("This unlock code is not valid. Check the code and try again."),
    };

    private string T(string text) => catalog.Translate(text);
}
