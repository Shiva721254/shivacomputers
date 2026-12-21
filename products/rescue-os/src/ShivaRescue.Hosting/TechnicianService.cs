using System.Reflection;
using Microsoft.Data.Sqlite;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Reporting.Pdf;
using ShivaRescue.Application.Workflows;

namespace ShivaRescue.Hosting;

/// <summary>What the technician app shows about the machine it runs on.</summary>
/// <param name="Version">Version of the technician tool.</param>
/// <param name="Description">Detected host, for example "Shiva Rescue OS live system (Linux …)".</param>
/// <param name="IsPrivileged">Running as root/administrator (needed for SMART and the OEM key check).</param>
/// <param name="EnforcesReadOnlyDisks">True on the rescue system: disks are only admitted when the kernel reports them read-only.</param>
/// <param name="DevelopmentKey">The development serial-hash key is in use (hashes are not private).</param>
/// <param name="HasAdapters">This host has diagnostic adapters; false means every check reports Unsupported.</param>
public sealed record TechnicianHostInfo(string Version, string Description, bool IsPrivileged, bool EnforcesReadOnlyDisks, bool DevelopmentKey, bool HasAdapters);

/// <summary>
/// The only door from a graphical host into the engine. It deliberately exposes Application and Domain
/// types only, so the UI project cannot reach the executor, the tool manifest or the device adapters
/// (enforced by an architecture test).
/// </summary>
public interface ITechnicianService
{
    TechnicianHostInfo Info { get; }

    /// <summary>Records consent, runs the read-only full-diagnostics workflow and stores the JSON report.</summary>
    Task<DiagnosticJobResult> RunDiagnosticsAsync(DiagnosticJobRequest request, IProgress<StepProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Stores the customer PDF report next to the JSON report and returns its path.</summary>
    string SavePdf(DiagnosticJobResult result, ReportLanguage language);

    /// <summary>The most recently updated jobs from the job database; empty when it cannot be read.</summary>
    IReadOnlyList<JobSummary> RecentJobs(int limit);
}

/// <summary>Default <see cref="ITechnicianService"/>: one job at a time on the shared composition root.</summary>
public sealed class TechnicianService : ITechnicianService
{
    public const string DiagnosticsWorkflowId = "full-diagnostics";
    private readonly DiagnosticSession _session;
    private int _running;

    public TechnicianService(RescueHost host, string version)
    {
        ArgumentNullException.ThrowIfNull(host);
        _session = new DiagnosticSession(host, version);
        Info = new TechnicianHostInfo(version, host.Host.Description, host.Host.IsPrivileged, host.EnforcesReadOnlyDisks, host.DevelopmentKey, host.HasAdapters);
    }

    public TechnicianHostInfo Info { get; }

    /// <exception cref="UnauthorizedAccessException">The serial-hash key needs root; start the app with administrator rights.</exception>
    public static TechnicianService Create(HostOptions? options = null) =>
        new(RescueHost.Build(options ?? new HostOptions()), ToolVersion());

    public static string ToolVersion() =>
        Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? typeof(TechnicianService).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public async Task<DiagnosticJobResult> RunDiagnosticsAsync(DiagnosticJobRequest request, IProgress<StepProgress>? progress, CancellationToken cancellationToken)
    {
        var workflow = LoadDiagnosticsWorkflow();
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            throw new InvalidOperationException("A diagnostic job is already running.");
        }

        try
        {
            var prepared = _session.Start(request);
            return await _session.RunAsync(prepared, workflow, progress, cancellationToken);
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    public string SavePdf(DiagnosticJobResult result, ReportLanguage language) => _session.SavePdf(result, language);

    public IReadOnlyList<JobSummary> RecentJobs(int limit)
    {
        try
        {
            return _session.RecentJobs(limit: limit);
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return [];
        }
    }

    private WorkflowDefinition LoadDiagnosticsWorkflow()
    {
        var loaded = _session.Host.FindWorkflow(DiagnosticsWorkflowId);
        return loaded.Definition
            ?? throw new InvalidOperationException($"Workflow '{DiagnosticsWorkflowId}' could not be loaded: {string.Join("; ", loaded.Errors)}");
    }
}
