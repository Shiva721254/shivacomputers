namespace Shiva.DevOps.Domain;

/// <summary>Project-scoped roles. Owner authority is global and not a membership.</summary>
public enum ProjectRole
{
    Observer = 0,
    Auditor = 1,
}

public sealed class ProjectMembership
{
    private ProjectMembership()
    {
    }

    public Guid ProjectId { get; private set; }
    public Guid UserId { get; private set; }
    public ProjectRole Role { get; private set; }
    public DateTimeOffset GrantedAt { get; private set; }

    public static ProjectMembership Grant(Guid projectId, Guid userId, ProjectRole role, DateTimeOffset now) =>
        new() { ProjectId = projectId, UserId = userId, Role = role, GrantedAt = now.ToUniversalTime() };
}
