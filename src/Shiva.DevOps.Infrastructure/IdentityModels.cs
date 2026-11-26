using Microsoft.AspNetCore.Identity;

namespace Shiva.DevOps.Infrastructure;

/// <summary>Framework-managed identity user with a UUID key. No public registration exists.</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AppRole : IdentityRole<Guid>
{
    public AppRole()
    {
    }

    public AppRole(string name)
        : base(name)
    {
        Id = Guid.CreateVersion7();
        NormalizedName = name.ToUpperInvariant();
    }
}
