namespace ShivaUsbCreator.Core.Localization;

public static class Catalog
{
    private static readonly IReadOnlyDictionary<string, string> En = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["app.title"] = "Shiva Computers — Technician USB Creator",
        ["usage.summary"] = "Usage: ShivaUsbCreator <list|verify|create> [options]",
        ["list.none"] = "No removable USB drives found.",
        ["list.header"] = "Safe removable USB drives:",
        ["verify.ok"] = "ISO verified (hybrid MBR + SHA-256 OK).",
        ["create.admin_required"] = "Administrator privileges are required to write to a USB disk. Please run PowerShell as Administrator.",
        ["create.confirm_prompt"] = "WARNING: ALL DATA ON DISK {0} ({1}) WILL BE ERASED. Type 'ERASE DISK {0}' to continue:",
        ["create.cancelled"] = "Cancelled. No changes were made to the USB disk.",
        ["create.done"] = "Technician USB created and verified via SHA-256 read-back.",
        ["create.tools_added"] = "SHIVA-TOOLS partition created and technician tools copied.",
        ["error.prefix"] = "Error:"
    };

    private static readonly IReadOnlyDictionary<string, string> Nl = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["app.title"] = "Shiva Computers — Technicus USB-maker",
        ["usage.summary"] = "Gebruik: ShivaUsbCreator <list|verify|create> [opties]",
        ["list.none"] = "Geen verwisselbare USB-stations gevonden.",
        ["list.header"] = "Veilige verwisselbare USB-stations:",
        ["verify.ok"] = "ISO geverifieerd (hybride MBR + SHA-256 in orde).",
        ["create.admin_required"] = "Administratorrechten zijn vereist om naar een USB-schijf te schrijven. Start PowerShell als Administrator.",
        ["create.confirm_prompt"] = "WAARSCHUWING: ALLE GEGEVENS OP SCHIJF {0} ({1}) WORDEN GEWIST. Typ 'ERASE DISK {0}' om door te gaan:",
        ["create.cancelled"] = "Geannuleerd. Er zijn geen wijzigingen aangebracht op de USB-schijf.",
        ["create.done"] = "Technicus-USB aangemaakt en geverifieerd met SHA-256 terugleescontrole.",
        ["create.tools_added"] = "SHIVA-TOOLS-partitie aangemaakt en technicus-tools gekopieerd.",
        ["error.prefix"] = "Fout:"
    };

    public static IReadOnlyCollection<string> EnglishKeys => En.Keys.ToArray();

    public static IReadOnlyCollection<string> DutchKeys => Nl.Keys.ToArray();

    public static string Get(string key, string? lang = null)
    {
        IReadOnlyDictionary<string, string> table = string.Equals(lang, "nl", StringComparison.OrdinalIgnoreCase) ? Nl : En;
        return table.TryGetValue(key, out string? value) ? value : key;
    }
}
