using EventFlow.Application.Catalog;
using EventFlow.Infrastructure.Caching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EventFlow.Infrastructure.Persistence.Interceptors;

/// <summary>
/// One place that lists the save interceptors, used by the app and by unit-test databases alike,
/// so tests never run without behaviour production has.
/// </summary>
public static class InterceptorRegistration
{
    public static IServiceCollection AddSaveInterceptors(this IServiceCollection services)
    {
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<ConcurrencyStampInterceptor>();
        services.AddScoped<AppendOnlyInterceptor>();
        // Needs an IDistributedCache (Redis in the app, in-memory in unit tests).
        services.TryAddSingleton<IPublicCatalogCache, PublicCatalogCache>();
        services.AddScoped<CatalogCacheInvalidationInterceptor>();
        return services;
    }

    public static DbContextOptionsBuilder UseSaveInterceptors(this DbContextOptionsBuilder options, IServiceProvider services) =>
        options.AddInterceptors(
            services.GetRequiredService<AuditableEntityInterceptor>(),
            services.GetRequiredService<ConcurrencyStampInterceptor>(),
            services.GetRequiredService<AppendOnlyInterceptor>(),
            services.GetRequiredService<CatalogCacheInvalidationInterceptor>());
}
