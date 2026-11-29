using ShivaRescue.Application.Abstractions;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Workflows;

/// <summary>
/// Shared state for one workflow run. Results that several steps need (such as the disk inventory)
/// are read once and cached here, so a check is implemented and executed in one place.
/// </summary>
public sealed class WorkflowContext(RepairJob job, PlatformServices platform, WorkflowDefinition workflow, TimeProvider? time = null)
{
    private readonly List<Finding> _findings = [];
    private Task<CapabilityResult<IReadOnlyList<StorageDevice>>>? _inventory;

    public RepairJob Job { get; } = job;

    public PlatformServices Platform { get; } = platform;

    public WorkflowDefinition Workflow { get; } = workflow;

    public TimeProvider Time { get; } = time ?? TimeProvider.System;

    public IReadOnlyList<Finding> Findings => _findings;

    /// <summary>Index of the step currently running.</summary>
    public int CurrentStepIndex { get; internal set; }

    public HostEnvironment? Host { get; set; }

    internal void AddFindings(IEnumerable<Finding> findings) => _findings.AddRange(findings);

    /// <summary>Disk inventory, read once per run and shared by every storage step.</summary>
    public Task<CapabilityResult<IReadOnlyList<StorageDevice>>> GetStorageInventoryAsync(CancellationToken cancellationToken) =>
        _inventory ??= Platform.Storage.GetInventoryAsync(cancellationToken);
}

/// <summary>An approved, reusable unit of work that workflows reference by ID.</summary>
public interface IWorkflowAction
{
    string Id { get; }

    TimeSpan DefaultTimeout { get; }

    Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken);
}

/// <summary>The actions implemented in this build. Only catalogued IDs can be registered.</summary>
public sealed class ActionRegistry
{
    private readonly Dictionary<string, IWorkflowAction> _actions = new(StringComparer.Ordinal);

    public ActionRegistry(IEnumerable<IWorkflowAction> actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        foreach (var action in actions)
        {
            if (ActionCatalog.Find(action.Id) is null)
            {
                throw new ArgumentException($"Action '{action.Id}' is not in the action catalog.", nameof(actions));
            }

            if (!_actions.TryAdd(action.Id, action))
            {
                throw new ArgumentException($"Action '{action.Id}' is registered twice.", nameof(actions));
            }
        }
    }

    public IReadOnlyCollection<string> Implemented => _actions.Keys;

    public IWorkflowAction? Find(string id) => _actions.GetValueOrDefault(id);
}
