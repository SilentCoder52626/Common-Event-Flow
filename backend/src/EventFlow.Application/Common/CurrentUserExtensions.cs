namespace EventFlow.Application.Common;

public static class CurrentUserExtensions
{
    /// <summary>
    /// The user id of an authenticated request. Endpoints are secure by default, so a missing id
    /// here is a programming error (e.g. an anonymous endpoint calling this), not a client error.
    /// </summary>
    public static Guid RequireUserId(this ICurrentUser currentUser) =>
        currentUser.UserId ?? throw new InvalidOperationException("This operation requires an authenticated user.");
}
