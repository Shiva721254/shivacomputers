using Avalonia.Data.Converters;
using Avalonia.Media;
using ShivaRescue.Domain;

namespace ShivaRescue.App.Views;

/// <summary>Status colours on screen; the same hues as the customer PDF.</summary>
public static class StatusBrushes
{
    public static readonly IValueConverter FromStatus = new FuncValueConverter<FindingStatus?, IBrush>(status => status switch
    {
        FindingStatus.Pass => Brush(0x22, 0x8C, 0x45),
        FindingStatus.Info or FindingStatus.Detected => Brush(0x42, 0x73, 0xA6),
        FindingStatus.Degraded => Brush(0xDB, 0x99, 0x0D),
        FindingStatus.Repair => Brush(0xE0, 0x61, 0x0D),
        FindingStatus.Critical => Brush(0xC2, 0x1A, 0x1F),
        _ => Brush(0x8C, 0x91, 0x99),
    });

    public static readonly IValueConverter HostBanner = new FuncValueConverter<bool, IBrush>(safe =>
        safe ? Brush(0xE3, 0xF4, 0xE8) : Brush(0xFD, 0xF1, 0xD8));

    private static SolidColorBrush Brush(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));
}
