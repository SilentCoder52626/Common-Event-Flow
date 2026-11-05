namespace EventFlow.Domain.Identity;

/// <summary>Platform-level account status, separate from Identity lockout (which handles failed sign-ins).</summary>
public enum UserStatus
{
    Active = 0,

    /// <summary>Suspended by an administrator (FR-ADM-01); cannot sign in.</summary>
    Suspended = 1,

    /// <summary>Deactivated at the user's request (FR-ACC-11); records kept for retention rules.</summary>
    Deactivated = 2,
}
