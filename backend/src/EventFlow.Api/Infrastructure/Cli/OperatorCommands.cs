using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;

namespace EventFlow.Api.Infrastructure.Cli;

/// <summary>
/// One-off operator commands run with the API's configuration instead of starting the web server:
/// <code>
/// dotnet run --project src/EventFlow.Api -- grant-admin someone@example.com
/// dotnet run --project src/EventFlow.Api -- revoke-admin someone@example.com
/// </code>
/// The first administrator can only be created this way, by someone with database access.
/// </summary>
public static class OperatorCommands
{
    private static readonly string[] Names = ["grant-admin", "revoke-admin"];

    public static bool IsCommand(string[] args) => args.Length > 0 && Names.Contains(args[0], StringComparer.Ordinal);

    /// <returns>Process exit code.</returns>
    public static async Task<int> RunAsync(string[] args, IServiceProvider services)
    {
        if (args.Length != 2 || string.IsNullOrWhiteSpace(args[1]))
        {
            await Console.Error.WriteLineAsync($"Usage: {args[0]} <email>");
            return 2;
        }

        await using var scope = services.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<IRoleAdministration>();
        var email = args[1];

        try
        {
            if (args[0] == "grant-admin")
            {
                var changed = await roles.GrantAsync(email, PlatformRoles.Admin, CancellationToken.None);
                Console.WriteLine(changed ? $"Granted Admin to {email}." : $"{email} is already an Admin.");
            }
            else
            {
                var changed = await roles.RevokeAsync(email, PlatformRoles.Admin, CancellationToken.None);
                Console.WriteLine(changed ? $"Removed Admin from {email}." : $"{email} was not an Admin.");
            }

            Console.WriteLine("The change applies to their next sign-in or token refresh (within the access-token lifetime).");
            return 0;
        }
        catch (DomainException ex)
        {
            await Console.Error.WriteLineAsync(ex.Message);
            return 1;
        }
    }
}
