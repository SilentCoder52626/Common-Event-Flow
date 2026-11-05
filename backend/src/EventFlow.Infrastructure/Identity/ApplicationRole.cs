using Microsoft.AspNetCore.Identity;

namespace EventFlow.Infrastructure.Identity;

/// <summary>
/// Platform-level role such as Admin. Event ownership is not a role; it is checked per event
/// with resource-based authorization (PRD §4.6).
/// </summary>
public sealed class ApplicationRole : IdentityRole<Guid>
{
    public ApplicationRole()
    {
        Id = Guid.NewGuid();
    }

    public ApplicationRole(string roleName)
        : this()
    {
        Name = roleName;
    }
}
