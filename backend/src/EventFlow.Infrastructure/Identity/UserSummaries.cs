using EventFlow.Application.Identity;

namespace EventFlow.Infrastructure.Identity;

internal static class UserSummaries
{
    public static UserSummary From(ApplicationUser user, IEnumerable<string> roles) =>
        new(user.Id, user.Email ?? string.Empty, user.Name, user.EmailConfirmed, roles.Order(StringComparer.Ordinal).ToList());
}
