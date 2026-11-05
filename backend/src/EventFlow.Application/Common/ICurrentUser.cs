namespace EventFlow.Application.Common;

/// <summary>The authenticated user of the current operation, if any.</summary>
public interface ICurrentUser
{
    /// <summary>Null for anonymous requests and background jobs.</summary>
    Guid? UserId { get; }
}
