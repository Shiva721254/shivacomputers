using System.Globalization;
using System.Text;

namespace Shiva.DevOps.Domain;

/// <summary>Bounded plain-text validation shared by all governance records. Text is data, never markup or commands.</summary>
public static class GovText
{
    /// <summary>
    /// NFC-normalizes (really, since R02: fails closed if normalization is unavailable), rejects invalid Unicode,
    /// unassigned code points (so NFC results stay stable across Unicode/ICU versions) and control characters
    /// (newline/tab only in multi-line text).
    /// </summary>
    public static string Required(string field, string? value, int maxChars, bool multiline = false)
    {
        var text = Normalize(field, value, multiline);
        if (text.Length == 0)
        {
            throw new DomainValidationException(field, "Required.");
        }

        if (text.Length > maxChars || Encoding.UTF8.GetByteCount(text) > maxChars * 4)
        {
            throw new DomainValidationException(field, $"At most {maxChars} characters.");
        }

        return text;
    }

    /// <summary>Absent, empty or whitespace-only optional text is treated as not supplied.</summary>
    public static string? Optional(string field, string? value, int maxChars, bool multiline = false) =>
        string.IsNullOrWhiteSpace(value) ? null : Required(field, value, maxChars, multiline);

    private static string Normalize(string field, string? value, bool multiline)
    {
        var raw = value ?? string.Empty;
        foreach (var c in raw)
        {
            if (char.IsSurrogate(c))
            {
                continue;
            }

            if (char.IsControl(c) && !(multiline && c is '\n' or '\t' or '\r'))
            {
                throw new DomainValidationException(field, "Control characters are not allowed.");
            }
        }

        for (var i = 0; i < raw.Length; i++)
        {
            if (char.IsHighSurrogate(raw[i]) && (i + 1 >= raw.Length || !char.IsLowSurrogate(raw[i + 1])))
            {
                throw new DomainValidationException(field, "Invalid Unicode.");
            }

            if (char.IsLowSurrogate(raw[i]) && (i == 0 || !char.IsHighSurrogate(raw[i - 1])))
            {
                throw new DomainValidationException(field, "Invalid Unicode.");
            }
        }

        for (var i = 0; i < raw.Length; i++)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(raw, i) == UnicodeCategory.OtherNotAssigned)
            {
                throw new DomainValidationException(field, "Unassigned Unicode code points are not allowed.");
            }

            if (char.IsHighSurrogate(raw[i]))
            {
                i++;
            }
        }

        Canonical.RequireNormalization();
        var normalized = raw.Normalize(NormalizationForm.FormC);
        return multiline ? normalized.Replace("\r\n", "\n", StringComparison.Ordinal).Trim() : normalized.Trim();
    }

    /// <summary>Planning codes reuse the accepted project-code convention.</summary>
    public static string Code(string field, string? value)
    {
        try
        {
            return Project.ValidateCode(value ?? string.Empty);
        }
        catch (DomainValidationException)
        {
            throw new DomainValidationException(field, "Use 2–32 characters: a letter, then letters, digits or hyphens.");
        }
    }

    /// <summary>Server timestamps are truncated to PostgreSQL precision so stored and canonical values agree.</summary>
    public static DateTimeOffset Micro(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - (utc.Ticks % 10), TimeSpan.Zero);
    }

    public static string Stamp(DateTimeOffset value) => Micro(value).UtcDateTime.ToString(Canonical.TimestampFormat, CultureInfo.InvariantCulture);
}

public enum MilestoneState
{
    Draft = 0,
    Active = 1,
    Closed = 2,
    Cancelled = 3,
}

public enum DevelopmentTaskType
{
    Planning = 0,
    Execution = 1,
}

public enum DevelopmentTaskState
{
    Draft = 0,
    Ready = 1,
    Blocked = 2,
    Cancelled = 3,
    PlanningComplete = 4,
}

/// <summary>Project-scoped milestone. Draft → Active → Closed, or Draft/Active → Cancelled (terminal).</summary>
public sealed class Milestone
{
    private Milestone()
    {
        Code = Title = Description = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public string Code { get; private set; }
    public string Title { get; private set; }
    public string Description { get; private set; }
    public MilestoneState State { get; private set; }
    public long Version { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static Milestone Create(Guid projectId, string code, string title, string? description, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        ProjectId = projectId,
        Code = GovText.Code("code", code),
        Title = GovText.Required("title", title, 160),
        Description = GovText.Optional("description", description, 4000, multiline: true) ?? string.Empty,
        State = MilestoneState.Draft,
        Version = 1,
        CreatedAt = GovText.Micro(now),
        UpdatedAt = GovText.Micro(now),
    };

    public bool AcceptsTasks => State is MilestoneState.Draft or MilestoneState.Active;

    /// <summary>
    /// Applies an edit. Closing requires every non-cancelled task to be a completed planning task: an execution milestone
    /// can never be closed as "complete" in Phase 2.
    /// </summary>
    public void Update(string? title, string? description, MilestoneState? state, IReadOnlyCollection<DevelopmentTask> tasks, DateTimeOffset now)
    {
        if (title is null && description is null && state is null)
        {
            throw new DomainValidationException("body", "Nothing to change.");
        }

        if (State is MilestoneState.Closed or MilestoneState.Cancelled)
        {
            throw new GovernanceRuleException("milestone_terminal", "Closed or cancelled milestones cannot change.");
        }

        if (title is not null)
        {
            Title = GovText.Required("title", title, 160);
        }

        if (description is not null)
        {
            Description = GovText.Optional("description", description, 4000, multiline: true) ?? string.Empty;
        }

        if (state is { } next && next != State)
        {
            var allowed = (State, next) switch
            {
                (MilestoneState.Draft, MilestoneState.Active) => true,
                (MilestoneState.Active, MilestoneState.Closed) => true,
                (MilestoneState.Draft or MilestoneState.Active, MilestoneState.Cancelled) => true,
                _ => false,
            };
            if (!allowed)
            {
                throw new GovernanceRuleException("invalid_transition", $"A milestone cannot move from {State} to {next}.");
            }

            if (next == MilestoneState.Closed)
            {
                var open = tasks.Where(t => t.State != DevelopmentTaskState.Cancelled).ToList();
                if (open.Count == 0 || open.Any(t => t.State != DevelopmentTaskState.PlanningComplete))
                {
                    throw new GovernanceRuleException("milestone_not_complete",
                        "Only a milestone whose non-cancelled tasks are all completed planning tasks can close; execution work is never complete in Phase 2.");
                }
            }

            State = next;
        }

        Version++;
        UpdatedAt = GovText.Micro(now);
    }
}

/// <summary>Stable requirement identity; content lives in append-only revisions.</summary>
public sealed class Requirement
{
    private Requirement()
    {
        Code = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid MilestoneId { get; private set; }
    public string Code { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static Requirement Create(Guid projectId, Guid milestoneId, string code, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        ProjectId = projectId,
        MilestoneId = milestoneId,
        Code = GovText.Code("code", code),
        CreatedAt = GovText.Micro(now),
    };
}

public sealed record AcceptanceCriterion(string Code, string Text);

/// <summary>Immutable requirement revision 1..n with a content digest over its canonical form.</summary>
public sealed class RequirementRevision
{
    public const int MaxCriteria = 50;

    private RequirementRevision()
    {
        Title = Body = AcceptanceCriteria = ContentDigest = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid RequirementId { get; private set; }
    public int Revision { get; private set; }
    public string Title { get; private set; }
    public string Body { get; private set; }

    /// <summary>Canonical JSON array of criteria (ordered as supplied; index is part of the content).</summary>
    public string AcceptanceCriteria { get; private set; }
    public string ContentDigest { get; private set; }
    public Guid AuthorId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static RequirementRevision Create(Guid projectId, Guid requirementId, int revision, string title, string body,
        IReadOnlyList<AcceptanceCriterion>? criteria, Guid authorId, DateTimeOffset now)
    {
        var cleanTitle = GovText.Required("title", title, 160);
        var cleanBody = GovText.Required("body", body, 12000, multiline: true);
        var list = ValidateCriteria(criteria);
        var criteriaJson = Canonical.SerializeText(list.Select((c, i) => (object?)Canonical.Obj(("code", c.Code), ("index", i), ("text", c.Text))).ToList());
        var content = Canonical.SerializeText(Canonical.Obj(("acceptanceCriteria", Canonical.Raw(criteriaJson)), ("body", cleanBody), ("title", cleanTitle)));
        return new RequirementRevision
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            RequirementId = requirementId,
            Revision = revision >= 1 ? revision : throw new DomainValidationException("revision", "Must be positive."),
            Title = cleanTitle,
            Body = cleanBody,
            AcceptanceCriteria = criteriaJson,
            ContentDigest = Canonical.Digest("requirement", content),
            AuthorId = authorId,
            CreatedAt = GovText.Micro(now),
        };
    }

    public static IReadOnlyList<AcceptanceCriterion> ValidateCriteria(IReadOnlyList<AcceptanceCriterion>? criteria)
    {
        if (criteria is null || criteria.Count is < 1 or > MaxCriteria)
        {
            throw new DomainValidationException("acceptanceCriteria", $"Provide 1–{MaxCriteria} criteria.");
        }

        var result = criteria.Select((c, i) => new AcceptanceCriterion(GovText.Code($"acceptanceCriteria[{i}].code", c?.Code),
            GovText.Required($"acceptanceCriteria[{i}].text", c?.Text, 1000, multiline: true))).ToList();
        if (result.Select(c => c.Code).Distinct(StringComparer.Ordinal).Count() != result.Count)
        {
            throw new DomainValidationException("acceptanceCriteria", "Criterion codes must be unique.");
        }

        return result;
    }
}

/// <summary>Versioned development task. Execution tasks are never completed or accepted in Phase 2.</summary>
public sealed class DevelopmentTask
{
    public const int MaxTasksPerProject = 500;
    public const int MaxDependencies = 50;

    private DevelopmentTask()
    {
        Code = Title = Objective = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid MilestoneId { get; private set; }
    public string Code { get; private set; }
    public string Title { get; private set; }
    public string Objective { get; private set; }
    public DevelopmentTaskType TaskType { get; private set; }
    public DevelopmentTaskState State { get; private set; }
    public string? Blocker { get; private set; }
    public string? CompletionReference { get; private set; }
    public Guid? CompletedBy { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public long Version { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static DevelopmentTask Create(Guid projectId, Guid milestoneId, string code, string title, string objective, DevelopmentTaskType type, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        ProjectId = projectId,
        MilestoneId = milestoneId,
        Code = GovText.Code("code", code),
        Title = GovText.Required("title", title, 160),
        Objective = GovText.Required("objective", objective, 12000, multiline: true),
        TaskType = Enum.IsDefined(type) ? type : throw new DomainValidationException("taskType", "Unknown task type."),
        State = DevelopmentTaskState.Draft,
        Version = 1,
        CreatedAt = GovText.Micro(now),
        UpdatedAt = GovText.Micro(now),
    };

    public bool IsTerminal => State is DevelopmentTaskState.Cancelled or DevelopmentTaskState.PlanningComplete;

    /// <summary>Dependency, requirement-link and repository-declaration edits are allowed only while Draft.</summary>
    public void EnsureEditableDefinition()
    {
        if (State != DevelopmentTaskState.Draft)
        {
            throw new GovernanceRuleException("task_not_draft", "Return the task to Draft before changing its dependencies, requirements or repository bindings.");
        }
    }

    /// <summary>Material edits (including link/binding changes) always increment the version.</summary>
    public void Touch(DateTimeOffset now)
    {
        Version++;
        UpdatedAt = GovText.Micro(now);
    }

    public void Update(string? title, string? objective, DevelopmentTaskState? state, string? blocker, string? completionReference,
        bool prerequisitesComplete, Guid actorId, DateTimeOffset now)
    {
        if (title is null && objective is null && state is null && blocker is null && completionReference is null)
        {
            throw new DomainValidationException("body", "Nothing to change.");
        }

        if (IsTerminal)
        {
            throw new GovernanceRuleException("task_terminal", "Completed or cancelled tasks cannot change; create a new task instead.");
        }

        if (title is not null)
        {
            Title = GovText.Required("title", title, 160);
        }

        if (objective is not null)
        {
            Objective = GovText.Required("objective", objective, 12000, multiline: true);
        }

        var cleanBlocker = GovText.Optional("blocker", blocker, 1000, multiline: true);
        var cleanReference = completionReference is null ? null : ValidateReference(completionReference);
        var next = state ?? State;
        if (cleanReference is not null && next != DevelopmentTaskState.PlanningComplete)
        {
            throw new DomainValidationException("completionReference", "Only allowed when completing a planning task.");
        }

        if (next != State)
        {
            var allowed = (State, next) switch
            {
                (DevelopmentTaskState.Draft, DevelopmentTaskState.Ready) => true,
                (DevelopmentTaskState.Ready, DevelopmentTaskState.Blocked) => true,
                (DevelopmentTaskState.Blocked, DevelopmentTaskState.Ready) => true,
                (DevelopmentTaskState.Ready or DevelopmentTaskState.Blocked, DevelopmentTaskState.Draft) => true,
                (DevelopmentTaskState.Draft or DevelopmentTaskState.Ready or DevelopmentTaskState.Blocked, DevelopmentTaskState.Cancelled) => true,
                (DevelopmentTaskState.Ready, DevelopmentTaskState.PlanningComplete) => true,
                _ => false,
            };
            if (!allowed)
            {
                throw new GovernanceRuleException("invalid_transition", $"A task cannot move from {State} to {next}.");
            }

            if (next == DevelopmentTaskState.PlanningComplete)
            {
                if (TaskType != DevelopmentTaskType.Planning)
                {
                    throw new GovernanceRuleException("execution_not_completable", "Execution tasks cannot be completed or accepted in Phase 2.");
                }

                if (cleanReference is null)
                {
                    throw new DomainValidationException("completionReference", "A local evidence reference is required to attest planning completion.");
                }

                if (!prerequisitesComplete)
                {
                    throw new GovernanceRuleException("prerequisites_incomplete", "All prerequisites must be completed planning tasks first.");
                }

                CompletionReference = cleanReference;
                CompletedBy = actorId;
                CompletedAt = GovText.Micro(now);
            }

            State = next;
        }

        if (State == DevelopmentTaskState.Blocked)
        {
            Blocker = cleanBlocker ?? Blocker ?? throw new DomainValidationException("blocker", "A blocked task needs a blocker description.");
        }
        else if (cleanBlocker is not null)
        {
            throw new DomainValidationException("blocker", "Only a blocked task has a blocker.");
        }
        else
        {
            Blocker = null;
        }

        Version++;
        UpdatedAt = GovText.Micro(now);
    }

    /// <summary>A local evidence identifier: printable, no URL scheme, no filesystem or UNC path.</summary>
    public static string ValidateReference(string value)
    {
        var text = GovText.Required("completionReference", value, 300);
        if (text.Contains("://", StringComparison.Ordinal) || text.StartsWith('/') || text.StartsWith('\\') || text.Contains('\\', StringComparison.Ordinal)
            || (text.Length > 1 && text[1] == ':'))
        {
            throw new DomainValidationException("completionReference", "Use a local evidence identifier, not a URL or path.");
        }

        return text;
    }
}

public sealed class TaskDependency
{
    public Guid ProjectId { get; private set; }
    public Guid TaskId { get; private set; }
    public Guid PrerequisiteId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static TaskDependency Create(Guid projectId, Guid taskId, Guid prerequisiteId, DateTimeOffset now) =>
        taskId == prerequisiteId
            ? throw new GovernanceRuleException("dependency_cycle", "A task cannot depend on itself.")
            : new TaskDependency { ProjectId = projectId, TaskId = taskId, PrerequisiteId = prerequisiteId, CreatedAt = GovText.Micro(now) };
}

public sealed class TaskRequirementLink
{
    public Guid ProjectId { get; private set; }
    public Guid TaskId { get; private set; }
    public Guid RequirementRevisionId { get; private set; }
    public DateTimeOffset LinkedAt { get; private set; }

    public static TaskRequirementLink Create(Guid projectId, Guid taskId, Guid revisionId, DateTimeOffset now) =>
        new() { ProjectId = projectId, TaskId = taskId, RequirementRevisionId = revisionId, LinkedAt = GovText.Micro(now) };
}

/// <summary>
/// Owner-declared repository baseline for a task: exact repository/installation/account identity, observed ref,
/// commit and tree, and the declared file inventory. The inventory is a declaration, not fetched source evidence.
/// </summary>
public sealed class TaskRepository
{
    private TaskRepository()
    {
        Provider = RefName = CommitSha = TreeSha = BaselineInventory = InventoryDigest = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid TaskId { get; private set; }
    public Guid RepositoryId { get; private set; }
    public Guid InstallationId { get; private set; }
    public Guid AccountId { get; private set; }
    public string Provider { get; private set; }
    public long ExternalRepositoryId { get; private set; }
    public ProviderMode ProviderMode { get; private set; }
    public string RefName { get; private set; }
    public string CommitSha { get; private set; }
    public string TreeSha { get; private set; }
    public DateTimeOffset ObservedAt { get; private set; }
    public string BaselineInventory { get; private set; }
    public string InventoryDigest { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public string BindingKey => BindingKeys.Create(RepositoryId, RefName);

    public static TaskRepository Create(Guid projectId, Guid taskId, Guid repositoryId, Guid installationId, Guid accountId, string provider,
        long externalRepositoryId, ProviderMode mode, string refName, string commitSha, string treeSha, DateTimeOffset observedAt,
        IReadOnlyList<InventoryEntry> inventory, DateTimeOffset now)
    {
        if (mode != ProviderMode.Synthetic)
        {
            throw new GovernanceRuleException("provider_mode", "Only synthetic repositories can be bound in Phase 2.");
        }

        var clean = Inventory.Validate(inventory);
        var text = Inventory.CanonicalText(clean);
        return new TaskRepository
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            TaskId = taskId,
            RepositoryId = repositoryId,
            InstallationId = installationId,
            AccountId = accountId,
            Provider = provider,
            ExternalRepositoryId = externalRepositoryId > 0 ? externalRepositoryId : throw new DomainValidationException("externalRepositoryId", "Must be positive."),
            ProviderMode = mode,
            RefName = RefNames.Validate(refName),
            CommitSha = GitHashes.Validate(commitSha, "commitSha"),
            TreeSha = GitHashes.Validate(treeSha, "treeSha"),
            ObservedAt = GovText.Micro(observedAt),
            BaselineInventory = text,
            InventoryDigest = Canonical.Digest("inventory", text),
            CreatedAt = GovText.Micro(now),
        };
    }
}

public static class BindingKeys
{
    public static string Create(Guid repositoryId, string refName) => repositoryId.ToString("D") + ":" + refName;
}

/// <summary>Whole-graph dependency checks. Always given the complete project graph, never a page.</summary>
public static class DependencyGraph
{
    /// <summary>True when adding task → prerequisite would close a cycle (prerequisite already reaches task).</summary>
    public static bool WouldCycle(IEnumerable<(Guid Task, Guid Prerequisite)> edges, Guid task, Guid prerequisite)
    {
        if (task == prerequisite)
        {
            return true;
        }

        var next = edges.GroupBy(e => e.Task).ToDictionary(g => g.Key, g => g.Select(e => e.Prerequisite).ToList());
        var seen = new HashSet<Guid>();
        var stack = new Stack<Guid>();
        stack.Push(prerequisite);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current == task)
            {
                return true;
            }

            if (!seen.Add(current) || !next.TryGetValue(current, out var targets))
            {
                continue;
            }

            foreach (var t in targets)
            {
                stack.Push(t);
            }
        }

        return false;
    }

    /// <summary>Digest of a set of edges in canonical order (used to bind proposals to the exact graph).</summary>
    public static string Digest(IEnumerable<(Guid Task, Guid Prerequisite)> edges) =>
        Canonical.Digest("dependency-graph", Canonical.SerializeText(edges
            .OrderBy(e => e.Task.ToString("D"), StringComparer.Ordinal).ThenBy(e => e.Prerequisite.ToString("D"), StringComparer.Ordinal)
            .Select(e => (object?)Canonical.Obj(("prerequisite", e.Prerequisite), ("task", e.Task))).ToList()));
}

/// <summary>A domain rule violation that maps to 409 Conflict with a stable code.</summary>
public sealed class GovernanceRuleException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
