using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Jobs;

public static class JobRegistration
{
    /// <summary>
    /// The web host's recurring jobs. Only the API host calls this; operator commands and tests do not
    /// start them. "Jobs:Enabled": false turns them all off.
    /// </summary>
    public static IServiceCollection AddScheduledJobs(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddOptions<JobOptions>().Bind(configuration.GetSection(JobOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<JobOptions>, JobOptionsValidator>();

        services.AddSingleton<JobHeartbeats>(); // read by the "jobs" health check, even with jobs off
        var options = configuration.GetSection(JobOptions.SectionName).Get<JobOptions>() ?? new JobOptions();
        if (!options.Enabled)
        {
            return services;
        }

        services.AddScoped<ReservationExpiryJob>();
        services.AddHostedService(sp => new ScheduledJobRunner<ReservationExpiryJob>(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<TimeProvider>(),
            TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<JobOptions>>().Value.ReservationExpiry.IntervalSeconds),
            sp.GetRequiredService<ILogger<ScheduledJobRunner<ReservationExpiryJob>>>(),
            sp.GetRequiredService<JobHeartbeats>()));
        services.AddScoped<PaymentReconciliationJob>();
        services.AddHostedService(sp => new ScheduledJobRunner<PaymentReconciliationJob>(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<TimeProvider>(),
            TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<JobOptions>>().Value.PaymentReconciliation.IntervalSeconds),
            sp.GetRequiredService<ILogger<ScheduledJobRunner<PaymentReconciliationJob>>>(),
            sp.GetRequiredService<JobHeartbeats>()));
        services.AddScoped<NotificationDeliveryJob>();
        services.AddHostedService(sp => new ScheduledJobRunner<NotificationDeliveryJob>(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<TimeProvider>(),
            TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<JobOptions>>().Value.NotificationDelivery.IntervalSeconds),
            sp.GetRequiredService<ILogger<ScheduledJobRunner<NotificationDeliveryJob>>>(),
            sp.GetRequiredService<JobHeartbeats>()));
        services.AddScoped<EventCancellationJob>();
        services.AddHostedService(sp => new ScheduledJobRunner<EventCancellationJob>(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<TimeProvider>(),
            TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<JobOptions>>().Value.EventCancellation.IntervalSeconds),
            sp.GetRequiredService<ILogger<ScheduledJobRunner<EventCancellationJob>>>(),
            sp.GetRequiredService<JobHeartbeats>()));
        return services;
    }
}

public sealed class JobOptionsValidator : IValidateOptions<JobOptions>
{
    public ValidateOptionsResult Validate(string? name, JobOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var expiry = options.ReservationExpiry;
        var failures = new List<string>();
        if (expiry.IntervalSeconds is < 1 or > 3600)
        {
            failures.Add("Jobs:ReservationExpiry:IntervalSeconds must be between 1 and 3600.");
        }
        if (expiry.BatchSize is < 1 or > 1000)
        {
            failures.Add("Jobs:ReservationExpiry:BatchSize must be between 1 and 1000.");
        }
        var payments = options.PaymentReconciliation;
        if (payments.IntervalSeconds is < 5 or > 3600)
        {
            failures.Add("Jobs:PaymentReconciliation:IntervalSeconds must be between 5 and 3600.");
        }
        if (payments.BatchSize is < 1 or > 500)
        {
            failures.Add("Jobs:PaymentReconciliation:BatchSize must be between 1 and 500.");
        }
        var notifications = options.NotificationDelivery;
        if (notifications.IntervalSeconds is < 1 or > 300)
        {
            failures.Add("Jobs:NotificationDelivery:IntervalSeconds must be between 1 and 300.");
        }
        if (notifications.BatchSize is < 1 or > 200)
        {
            failures.Add("Jobs:NotificationDelivery:BatchSize must be between 1 and 200.");
        }
        var cancellations = options.EventCancellation;
        if (cancellations.IntervalSeconds is < 1 or > 600)
        {
            failures.Add("Jobs:EventCancellation:IntervalSeconds must be between 1 and 600.");
        }
        if (cancellations.BatchSize is < 1 or > 500)
        {
            failures.Add("Jobs:EventCancellation:BatchSize must be between 1 and 500.");
        }
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
