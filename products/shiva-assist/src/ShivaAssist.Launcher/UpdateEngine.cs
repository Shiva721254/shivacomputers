#pragma warning disable CA1835, CA1850, CA2016 // net48 compatibility
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace ShivaAssist.Launcher;

internal static class UpdateEngine
{
    public static string InstallDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ShivaComputers", "ShivaAssist");

    public static string InstalledExePath => Path.Combine(InstallDirectory, "ShivaAssist.exe");

    private static string InstalledHashPath => Path.Combine(InstallDirectory, "installed.sha256");

    public static async Task<string> EnsureLatestAsync(Action<string, int> report, CancellationToken ct)
    {
        Directory.CreateDirectory(InstallDirectory);
        LatestAppInfo latest;
        try
        {
            report("Checking for the latest version…", 5);
            latest = await FetchManifestAsync(ct).ConfigureAwait(false);
        }
        catch (Exception) when (File.Exists(InstalledExePath))
        {
            return InstalledExePath;
        }
        if (IsUpToDate(latest.Sha256)) return InstalledExePath;
        await DownloadAndVerifyAsync(latest, report, ct).ConfigureAwait(false);
        return InstalledExePath;
    }

    private static bool IsUpToDate(string expectedSha) =>
        File.Exists(InstalledExePath) && File.Exists(InstalledHashPath)
        && string.Equals(File.ReadAllText(InstalledHashPath).Trim(), expectedSha, StringComparison.OrdinalIgnoreCase);

    private static async Task<LatestAppInfo> FetchManifestAsync(CancellationToken ct)
    {
        using var client = CreateClient();
        using var response = await client.GetAsync(AppManifest.ManifestUrl, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        return AppManifest.Parse(json);
    }

    private static async Task DownloadAndVerifyAsync(LatestAppInfo info, Action<string, int> report, CancellationToken ct)
    {
        var temp = InstalledExePath + ".download";
        TryDelete(temp);
        try
        {
            await StreamDownloadAsync(info, temp, report, ct).ConfigureAwait(false);
            report("Verifying integrity…", 95);
            VerifyFileHash(temp, info.Sha256);
            ReplaceFile(temp, InstalledExePath);
            File.WriteAllText(InstalledHashPath, info.Sha256);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    private static async Task StreamDownloadAsync(LatestAppInfo info, string dest, Action<string, int> report, CancellationToken ct)
    {
        using var client = CreateClient();
        using var response = await client.GetAsync(AppManifest.ValidateDownloadUri(info.DownloadUrl), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
        var buffer = new byte[65536];
        long total = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > info.SizeBytes) throw new IOException("Download exceeded expected size.");
            await output.WriteAsync(buffer, 0, read, ct).ConfigureAwait(false);
            report($"Downloading Shiva Assist {info.Version}…", 10 + (int)(total * 80 / info.SizeBytes));
        }
        if (total != info.SizeBytes) throw new IOException("Download was incomplete.");
    }

    private static void VerifyFileHash(string path, string expectedSha)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        var actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
        if (!string.Equals(actual, expectedSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Downloaded file checksum did not match.");
    }

    private static void ReplaceFile(string source, string target)
    {
        if (File.Exists(target)) File.Delete(target);
        File.Move(source, target);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
    }

    private static HttpClient CreateClient() =>
        new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None })
        { Timeout = TimeSpan.FromMinutes(10) };
}
