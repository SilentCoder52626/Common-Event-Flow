using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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
        services.AddScoped<AppendOnlyAuditInterceptor>();
        return services;
    }

    public static DbContextOptionsBuilder UseSaveInterceptors(this DbContextOptionsBuilder options, IServiceProvider services) =>
        options.AddInterceptors(
            services.GetRequiredService<AuditableEntityInterceptor>(),
            services.GetRequiredService<ConcurrencyStampInterceptor>(),
            services.GetRequiredService<AppendOnlyAuditInterceptor>());
}
