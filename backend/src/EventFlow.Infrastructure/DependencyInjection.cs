using EventFlow.Application.Identity;
using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Identity.Sessions;
using EventFlow.Infrastructure.Identity.Tokens;
using EventFlow.Infrastructure.Persistence;
using EventFlow.Infrastructure.Persistence.Interceptors;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence, Identity and token services. The host must also register
    /// <see cref="Application.Common.ICurrentUser"/>, <see cref="TimeProvider"/> and authentication.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var sqlConnectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured. Run scripts/dev-setup.sh.");

        services.AddPersistence(sqlConnectionString);
        services.AddIdentityServices(configuration);
        return services;
    }

    public static IServiceCollection AddPersistence(this IServiceCollection services, string sqlConnectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sqlConnectionString);

        services.AddScoped<AuditableEntityInterceptor>();
        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            options.UseSqlServer(sqlConnectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                // Retries transient faults. Code that opens its own transaction must run it
                // through Database.CreateExecutionStrategy().ExecuteAsync(...) (needed from Phase 3.7).
                sql.EnableRetryOnFailure(maxRetryCount: 3);
            });
            options.AddInterceptors(sp.GetRequiredService<AuditableEntityInterceptor>());
        });
        return services;
    }

    /// <summary>
    /// Identity, sign-in and access tokens. Requires <see cref="AppDbContext"/> to be registered
    /// (unit tests register an in-memory one).
    /// </summary>
    public static IServiceCollection AddIdentityServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        services.AddOptions<UserSessionOptions>()
            .Bind(configuration.GetSection(UserSessionOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<UserSessionOptions>, UserSessionOptionsValidator>();

        services.AddIdentityCore<ApplicationUser>(IdentityPolicy.Apply)
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        services.AddSingleton<IAccessTokenService, AccessTokenService>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<SessionService>();
        services.AddScoped<ISessionService>(sp => sp.GetRequiredService<SessionService>());
        return services;
    }
}
