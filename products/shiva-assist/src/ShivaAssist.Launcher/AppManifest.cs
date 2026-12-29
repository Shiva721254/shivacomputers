#pragma warning disable CA2249 // net48 compatibility
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ShivaAssist.Launcher;

internal sealed class LatestAppInfo
{
    public string Version { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
}

internal static class AppManifest
{
    public const string ManifestUrl = "https://assist.shivacomputers.nl/downloads/shiva-assist/app-latest.json";
    public const long MaxPayloadBytes = 256L * 1024 * 1024;
    private static readonly Regex Hex64 = new Regex(@"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant);

    public static LatestAppInfo Parse(string json)
    {
        var serializer = new JavaScriptSerializer { MaxJsonLength = 65536 };
        if (serializer.DeserializeObject(json) is not Dictionary<string, object> root)
            throw new InvalidOperationException("Invalid update manifest.");
        var info = new LatestAppInfo
        {
            Version = ReadString(root, "version"),
            DownloadUrl = ReadString(root, "downloadUrl"),
            Sha256 = ReadString(root, "sha256").ToLowerInvariant(),
            SizeBytes = ReadLong(root, "sizeBytes"),
        };
        Validate(info);
        return info;
    }

    public static Uri ValidateDownloadUri(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443
            || uri.Host != "assist.shivacomputers.nl"
            || !uri.AbsolutePath.StartsWith("/downloads/shiva-assist/", StringComparison.Ordinal)
            || !uri.AbsolutePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0)
        {
            throw new InvalidOperationException("Unsupported download URL in update manifest.");
        }
        return uri;
    }

    private static void Validate(LatestAppInfo info)
    {
        _ = ValidateDownloadUri(info.DownloadUrl);
        if (string.IsNullOrWhiteSpace(info.Version) || !Hex64.IsMatch(info.Sha256)
            || info.SizeBytes <= 0 || info.SizeBytes > MaxPayloadBytes)
        {
            throw new InvalidOperationException("Update manifest verification fields are invalid.");
        }
    }

    private static string ReadString(Dictionary<string, object> map, string key) =>
        map.TryGetValue(key, out var val) && val is string s ? s : string.Empty;

    private static long ReadLong(Dictionary<string, object> map, string key) =>
        map.TryGetValue(key, out var val) ? Convert.ToInt64(val, System.Globalization.CultureInfo.InvariantCulture) : 0;
}
