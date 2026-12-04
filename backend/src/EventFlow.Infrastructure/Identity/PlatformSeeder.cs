using EventFlow.Application.Common;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Identity;

/// <summary>
/// The platform's first super administrator, from configuration. Locally scripts/dev-setup.sh
/// generates the password into the gitignored appsettings.json; elsewhere it comes from the
/// environment or a secret store. Used only to create the account: changing it later does not
/// change the password of an account that exists.
/// </summary>
public sealed class SuperAdminOptions
{
    public const string SectionName = "SuperAdmin";

    /// <summary>Empty: no super administrator is seeded.</summary>
    public string? Email { get; set; }

    public string Name { get; set; } = "Super Admin";

    /// <summary>Needed only to create the account; a CHANGE_ME placeholder is never used.</summary>
    public string? Password { get; set; }
}

public enum SuperAdminSeedOutcome
{
    /// <summary>No email configured.</summary>
    NotConfigured,

    /// <summary>The account exists and is already the super administrator.</summary>
    AlreadyInPlace,

    /// <summary>A new account was created as super administrator.</summary>
    Created,

    /// <summary>An existing account was made super administrator.</summary>
    Promoted,

    /// <summary>The account does not exist and no usable password is configured.</summary>
    MissingPassword,

    /// <summary>The configured password or email breaks the account rules.</summary>
    Rejected,
}

/// <param name="AccountsGivenUserRole">Accounts that had no role and are now regular users.</param>
/// <param name="SuperAdmin">What happened to the configured super administrator.</param>
/// <param name="Problems">Why it was rejected, if it was (never the password itself).</param>
public sealed record SeedResult(int AccountsGivenUserRole, SuperAdminSeedOutcome SuperAdmin, IReadOnlyList<string> Problems);

/// <summary>
/// Data every environment needs beyond the migrations; safe to run any number of times. Roles
/// themselves come with the migrations.
/// </summary>
public sealed class PlatformSeeder
{
    private const string Reason = "Super administrator from configuration.";

    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAuditTrail _audit;
    private readonly SuperAdminOptions _options;
    private readonly ILogger<PlatformSeeder> _logger;

    public PlatformSeeder(
        AppDbContext db, UserManager<ApplicationUser> users, IAuditTrail audit, IOptions<SuperAdminOptions> options, ILogger<PlatformSeeder> logger)
    {
        _db = db;
        _users = users;
        _audit = audit;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<SeedResult> SeedAsync(CancellationToken cancellationToken)
    {
        var backfilled = await GiveRolelessAccountsUserRoleAsync(cancellationToken);
        var (outcome, problems) = await SeedSuperAdminAsync(cancellationToken);
        return new SeedResult(backfilled, outcome, problems);
    }

    /// <summary>Every account has a role: older ones and any whose sign-up could not add it get User.</summary>
    private async Task<int> GiveRolelessAccountsUserRoleAsync(CancellationToken cancellationToken)
    {
        var roleless = await _db.Users.Where(u => !_db.UserRoles.Any(ur => ur.UserId == u.Id)).Select(u => u.Id).ToListAsync(cancellationToken);
        if (roleless.Count == 0)
        {
            return 0;
        }
        var userRoleId = await _db.Roles.Where(r => r.Name == PlatformRoles.User).Select(r => r.Id).SingleAsync(cancellationToken);
        _db.UserRoles.AddRange(roleless.Select(id => new IdentityUserRole<Guid> { UserId = id, RoleId = userRoleId }));
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Gave {Count} accounts without a role the {Role} role", roleless.Count, PlatformRoles.User);
        return roleless.Count;
    }

    private async Task<(SuperAdminSeedOutcome, IReadOnlyList<string>)> SeedSuperAdminAsync(CancellationToken cancellationToken)
    {
        var email = _options.Email?.Trim();
        if (string.IsNullOrEmpty(email))
        {
            _logger.LogInformation("No super administrator configured ({Section}:Email is empty)", SuperAdminOptions.SectionName);
            return (SuperAdminSeedOutcome.NotConfigured, []);
        }

        var user = await _users.FindByEmailAsync(email);
        if (user is not null)
        {
            return (await PromoteAsync(user, cancellationToken), []);
        }

        var password = _options.Password;
        if (string.IsNullOrWhiteSpace(password) || password.Contains("CHANGE_ME", StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "Super administrator {Email} not created: set {Section}:Password (scripts/dev-setup.sh generates one locally)",
                email, SuperAdminOptions.SectionName);
            return (SuperAdminSeedOutcome.MissingPassword, []);
        }

        user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            Name = string.IsNullOrWhiteSpace(_options.Name) ? "Super Admin" : _options.Name.Trim(),
            Status = UserStatus.Active,
            EmailConfirmed = true, // the operator vouches for the address; there is nobody to click a link
        };
        var created = await _users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            var problems = created.Errors.Select(e => e.Description).ToList();
            _logger.LogError("Super administrator {Email} not created: {Problems}", email, string.Join(" ", problems));
            return (SuperAdminSeedOutcome.Rejected, problems);
        }

        await AccountRoles.ReplaceAsync(_db, user.Id, PlatformRoles.SuperAdmin, cancellationToken);
        _audit.Record(AuditActions.UserRoleChanged, "User", user.Id, before: null, after: new { role = PlatformRoles.SuperAdmin, reason = Reason });
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogWarning("Created super administrator {UserId} ({Email}) from configuration", user.Id, email);
        return (SuperAdminSeedOutcome.Created, []);
    }

    /// <summary>An existing account becomes the super administrator; its password is left alone.</summary>
    private async Task<SuperAdminSeedOutcome> PromoteAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var current = await AccountRoles.PrimaryAsync(_db, user.Id, cancellationToken);
        var held = await _db.UserRoles.CountAsync(ur => ur.UserId == user.Id, cancellationToken);
        if (current == PlatformRoles.SuperAdmin && held == 1 && user.EmailConfirmed && user.Status == UserStatus.Active)
        {
            return SuperAdminSeedOutcome.AlreadyInPlace;
        }

        var tracked = await _db.Users.SingleAsync(u => u.Id == user.Id, cancellationToken);
        tracked.EmailConfirmed = true;
        if (tracked.Status != UserStatus.Active)
        {
            _logger.LogWarning("Super administrator {UserId} was {Status}; made active as configured", tracked.Id, tracked.Status);
            tracked.Status = UserStatus.Active;
        }
        if (current != PlatformRoles.SuperAdmin || held != 1)
        {
            await AccountRoles.ReplaceAsync(_db, tracked.Id, PlatformRoles.SuperAdmin, cancellationToken);
            _audit.Record(AuditActions.UserRoleChanged, "User", tracked.Id, before: new { role = current },
                after: new { role = PlatformRoles.SuperAdmin, reason = Reason });
        }
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogWarning("Made existing account {UserId} the super administrator from configuration (was {Role})", tracked.Id, current);
        return SuperAdminSeedOutcome.Promoted;
    }
}
