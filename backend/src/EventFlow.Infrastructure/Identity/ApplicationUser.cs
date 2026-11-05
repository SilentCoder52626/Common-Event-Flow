using EventFlow.Domain.Common;
using EventFlow.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace EventFlow.Infrastructure.Identity;

/// <summary>
/// Platform account (PRD §12.1). Identity supplies email, password hash, lockout, MFA and
/// security stamp; this class adds the profile and status fields EventFlow needs.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>, IAuditableEntity
{
    public ApplicationUser()
    {
        Id = Guid.NewGuid();
        SecurityStamp = Guid.NewGuid().ToString();
    }

    public string Name { get; set; } = string.Empty;

    public UserStatus Status { get; set; } = UserStatus.Active;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public Guid? UpdatedByUserId { get; set; }
}
