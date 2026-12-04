using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Identity;

internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.ToTable("Users", Schemas.Identity);

        builder.Property(u => u.Name).HasMaxLength(200).IsRequired();
        builder.Property(u => u.Status).IsRequired();
        builder.HasIndex(u => u.Status);

        // Identity's default index on NormalizedEmail is not unique; RequireUniqueEmail is
        // enforced in code, and this makes the database guarantee it too (PRD §12.8).
        builder.HasIndex(u => u.NormalizedEmail)
            .HasDatabaseName("UX_Users_NormalizedEmail")
            .IsUnique()
            .HasFilter("[NormalizedEmail] IS NOT NULL");
    }
}

internal sealed class ApplicationRoleConfiguration : IEntityTypeConfiguration<ApplicationRole>
{
    /// <summary>Fixed ids keep the seed stable across environments and migrations.</summary>
    internal static readonly Guid AdminRoleId = new("7d3c3f0e-5a4b-4f7e-9a1d-2f6b8c9e0a01");

    internal static readonly Guid UserRoleId = new("7d3c3f0e-5a4b-4f7e-9a1d-2f6b8c9e0a02");

    internal static readonly Guid SuperAdminRoleId = new("7d3c3f0e-5a4b-4f7e-9a1d-2f6b8c9e0a03");

    public void Configure(EntityTypeBuilder<ApplicationRole> builder)
    {
        builder.ToTable("Roles", Schemas.Identity);

        // Platform roles exist in every environment from the migrations onwards, so no startup
        // code has to create them. ConcurrencyStamp must be constant for seeding.
        builder.HasData(
            Seed(AdminRoleId, PlatformRoles.Admin, "b4c1b6f3-6a0e-4d6f-8f0e-admin-role-v1"),
            Seed(UserRoleId, PlatformRoles.User, "b4c1b6f3-6a0e-4d6f-8f0e-user-role-v1"),
            Seed(SuperAdminRoleId, PlatformRoles.SuperAdmin, "b4c1b6f3-6a0e-4d6f-8f0e-superadmin-role-v1"));
    }

    private static ApplicationRole Seed(Guid id, string name, string stamp) => new()
    {
        Id = id,
        Name = name,
        NormalizedName = name.ToUpperInvariant(),
        ConcurrencyStamp = stamp,
    };
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<IdentityUserRole<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityUserRole<Guid>> builder) => builder.ToTable("UserRoles", Schemas.Identity);
}

internal sealed class UserClaimConfiguration : IEntityTypeConfiguration<IdentityUserClaim<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityUserClaim<Guid>> builder) => builder.ToTable("UserClaims", Schemas.Identity);
}

internal sealed class UserLoginConfiguration : IEntityTypeConfiguration<IdentityUserLogin<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityUserLogin<Guid>> builder) => builder.ToTable("UserLogins", Schemas.Identity);
}

internal sealed class RoleClaimConfiguration : IEntityTypeConfiguration<IdentityRoleClaim<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityRoleClaim<Guid>> builder) => builder.ToTable("RoleClaims", Schemas.Identity);
}

internal sealed class UserTokenConfiguration : IEntityTypeConfiguration<IdentityUserToken<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityUserToken<Guid>> builder) => builder.ToTable("UserTokens", Schemas.Identity);
}
