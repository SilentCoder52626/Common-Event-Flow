using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Identity.Sessions;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context for the modular monolith. Each module keeps its tables in its own
/// SQL schema (identity, catalog, booking, ...) and its mappings in
/// <c>Persistence/Configurations/&lt;Module&gt;</c>.
/// </summary>
public sealed class AppDbContext
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder); // Identity's own mappings first, then ours override them.
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enums are stored as readable strings so data stays meaningful if enum order changes.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(50);

        // Money and quantities. Currency-specific rounding is applied in the domain, not here.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
    }
}
