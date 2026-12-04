namespace EventFlow.Domain.Identity;

/// <summary>
/// Platform-level roles (PRD §4.4). Every account has exactly one. Organizer is not a role: any
/// user can organize, and access to an event is checked per event (resource-based authorization).
/// </summary>
public static class PlatformRoles
{
    /// <summary>Everyone who signs up: books, organizes, manages their own account.</summary>
    public const string User = "User";

    /// <summary>Runs the platform: moderation, support lookups, refunds, settings.</summary>
    public const string Admin = "Admin";

    /// <summary>An administrator who also decides who the administrators are. Granted only by the seeder or the operator CLI.</summary>
    public const string SuperAdmin = "SuperAdmin";

    /// <summary>Highest first; an account's role is the highest it holds.</summary>
    public static readonly IReadOnlyList<string> All = [SuperAdmin, Admin, User];

    /// <summary>What a super administrator may give an account from the admin area.</summary>
    public static readonly IReadOnlyList<string> Assignable = [User, Admin];

    /// <summary>Roles that open the admin area.</summary>
    public static readonly IReadOnlyList<string> Staff = [Admin, SuperAdmin];

    public static bool IsKnown(string? role) => role is not null && All.Contains(role, StringComparer.Ordinal);

    /// <summary>The one role an account has; the highest if (from older data) it holds several, User if none.</summary>
    public static string Primary(IEnumerable<string> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        var held = roles.ToHashSet(StringComparer.Ordinal);
        return All.FirstOrDefault(held.Contains) ?? User;
    }
}
