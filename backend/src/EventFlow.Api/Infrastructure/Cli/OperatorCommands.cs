using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Identity;

namespace EventFlow.Api.Infrastructure.Cli;

/// <summary>
/// One-off operator commands run with the API's configuration instead of starting the web server:
/// <code>
/// dotnet run --project src/EventFlow.Api -- seed
/// dotnet run --project src/EventFlow.Api -- set-role someone@example.com Admin
/// dotnet run --project src/EventFlow.Api -- grant-admin someone@example.com
/// dotnet run --project src/EventFlow.Api -- revoke-admin someone@example.com
/// </code>
/// They need server access; in the web app only a super administrator changes roles, and only to
/// User or Admin. SuperAdmin is given here or by the seeder.
/// </summary>
public static class OperatorCommands
{
    private static readonly string[] Names = ["grant-admin", "revoke-admin", "set-role", "seed"];

    public static bool IsCommand(string[] args) => args.Length > 0 && Names.Contains(args[0], StringComparer.Ordinal);

    /// <returns>Process exit code: 0 done, 1 refused, 2 bad usage.</returns>
    public static async Task<int> RunAsync(string[] args, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(args);
        await using var scope = services.CreateAsyncScope();
        try
        {
            return args[0] switch
            {
                "seed" => await SeedAsync(args, scope.ServiceProvider),
                "set-role" => await SetRoleAsync(args, scope.ServiceProvider),
                _ => await AdminAsync(args, scope.ServiceProvider),
            };
        }
        catch (DomainException ex)
        {
            await Console.Error.WriteLineAsync(ex.Message);
            return 1;
        }
    }

    private static async Task<int> SeedAsync(string[] args, IServiceProvider services)
    {
        if (args.Length != 1)
        {
            await Console.Error.WriteLineAsync("Usage: seed");
            return 2;
        }
        var result = await services.GetRequiredService<PlatformSeeder>().SeedAsync(CancellationToken.None);
        Console.WriteLine($"Accounts given the {PlatformRoles.User} role: {result.AccountsGivenUserRole}.");
        Console.WriteLine(result.SuperAdmin switch
        {
            SuperAdminSeedOutcome.NotConfigured => "No super administrator configured (SuperAdmin:Email is empty).",
            SuperAdminSeedOutcome.AlreadyInPlace => "The super administrator is already in place.",
            SuperAdminSeedOutcome.Created => "Created the super administrator. Sign in with the configured email and password.",
            SuperAdminSeedOutcome.Promoted => "Made the existing account the super administrator; its password is unchanged.",
            SuperAdminSeedOutcome.MissingPassword => "Super administrator not created: set SuperAdmin:Password (scripts/dev-setup.sh generates one locally).",
            _ => $"Super administrator not created: {string.Join(" ", result.Problems)}",
        });
        return result.SuperAdmin is SuperAdminSeedOutcome.MissingPassword or SuperAdminSeedOutcome.Rejected ? 1 : 0;
    }

    private static async Task<int> SetRoleAsync(string[] args, IServiceProvider services)
    {
        if (args.Length != 3 || string.IsNullOrWhiteSpace(args[1]))
        {
            await Console.Error.WriteLineAsync($"Usage: set-role <email> <{string.Join("|", PlatformRoles.All)}>");
            return 2;
        }
        var change = await services.GetRequiredService<IRoleAdministration>().SetRoleAsync(args[1], args[2], CancellationToken.None);
        Console.WriteLine(change is null ? $"{args[1]} already has the {args[2]} role." : $"{args[1]}: {change.From} -> {change.To}.");
        PrintWhenEffective();
        return 0;
    }

    private static async Task<int> AdminAsync(string[] args, IServiceProvider services)
    {
        if (args.Length != 2 || string.IsNullOrWhiteSpace(args[1]))
        {
            await Console.Error.WriteLineAsync($"Usage: {args[0]} <email>");
            return 2;
        }
        var roles = services.GetRequiredService<IRoleAdministration>();
        var email = args[1];
        if (args[0] == "grant-admin")
        {
            var changed = await roles.GrantAsync(email, PlatformRoles.Admin, CancellationToken.None);
            Console.WriteLine(changed ? $"{email} is now an Admin." : $"{email} is already an Admin.");
        }
        else
        {
            var changed = await roles.RevokeAsync(email, PlatformRoles.Admin, CancellationToken.None);
            Console.WriteLine(changed ? $"{email} is now a regular User." : $"{email} was not an Admin.");
        }
        PrintWhenEffective();
        return 0;
    }

    private static void PrintWhenEffective() =>
        Console.WriteLine("Admin access follows at once; the web app shows the new menu after their next sign-in or token refresh.");
}
