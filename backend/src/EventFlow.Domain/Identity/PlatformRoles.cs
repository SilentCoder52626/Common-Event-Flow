namespace EventFlow.Domain.Identity;

/// <summary>
/// Platform-level roles (PRD §4.4). Organizer is not a role: any user can organize, and access to
/// an event is checked per event (resource-based authorization).
/// </summary>
public static class PlatformRoles
{
    public const string Admin = "Admin";

    public static readonly IReadOnlyList<string> All = [Admin];
}
