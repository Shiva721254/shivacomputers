using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Worker;

public sealed class MirrorSyncOptions
{
    public TimeSpan Interval { get; init; } = TimeSpan.FromMinutes(15);
}

/// <summary>
/// SDM-P04-F02. Periodically refreshes the mirrors of every task-bound GitHub repository. Does nothing while GitHub
/// access is off. One repository's failure is logged by category and does not stop the others.
/// </summary>
public sealed partial class MirrorSyncWorker(IServiceScopeFactory scopes, IGitHubWriteTokens tokens, MirrorSyncOptions options, ILogger<MirrorSyncWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!tokens.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        using var timer = new PeriodicTimer(options.Interval);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var sync = scope.ServiceProvider.GetRequiredService<IMirrorSync>();
        var synced = 0;
        foreach (var id in await sync.BoundRepositoriesAsync(ct))
        {
            try
            {
                await sync.SyncAsync(id, ct);
                synced++;
            }
            catch (Exception ex) when (ex is MirrorSyncException or GitHubWriteException)
            {
                LogFailure(logger, id, ex is MirrorSyncException m ? m.Code : ((GitHubWriteException)ex).Code);
            }
        }

        return synced;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Mirror sync disabled (GitHub:WriteMode=Off); mirrors stay operator-provided")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mirror sync failed for repository {RepositoryId}: {Code}")]
    private static partial void LogFailure(ILogger logger, Guid repositoryId, string code);
}
