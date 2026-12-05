using EventFlow.Infrastructure.Jobs;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EventFlow.UnitTests.Jobs;

/// <summary>Monitoring the background jobs (Phase 10.5): stalled or failing jobs show as Degraded.</summary>
public sealed class JobsHealthCheckTests
{
    private readonly TestClock _clock = new(new DateTimeOffset(2027, 1, 10, 9, 0, 0, TimeSpan.Zero));
    private readonly JobHeartbeats _beats = new();

    private async Task<HealthCheckResult> CheckAsync() => await new JobsHealthCheck(_beats, _clock).CheckHealthAsync(new HealthCheckContext());

    [Fact]
    public async Task Jobs_that_keep_completing_are_healthy()
    {
        _beats.Started("ReservationExpiryJob", TimeSpan.FromSeconds(30), _clock.GetUtcNow());
        _clock.Advance(TimeSpan.FromSeconds(30));
        _beats.Completed("ReservationExpiryJob", _clock.GetUtcNow());

        (await CheckAsync()).Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task No_jobs_running_is_healthy()
        => (await CheckAsync()).Status.Should().Be(HealthStatus.Healthy);

    [Fact]
    public async Task A_job_that_stops_completing_is_degraded_after_three_intervals_or_two_minutes()
    {
        _beats.Started("NotificationDeliveryJob", TimeSpan.FromSeconds(5), _clock.GetUtcNow());
        _beats.Completed("NotificationDeliveryJob", _clock.GetUtcNow());

        _clock.Advance(TimeSpan.FromSeconds(110));
        (await CheckAsync()).Status.Should().Be(HealthStatus.Healthy, "short intervals still get two minutes");
        _clock.Advance(TimeSpan.FromSeconds(20));
        var result = await CheckAsync();
        result.Status.Should().Be(HealthStatus.Degraded, "not Unhealthy: the instance still serves requests");
        result.Description.Should().Contain("NotificationDeliveryJob has not completed a run for 130s");
    }

    [Fact]
    public async Task A_job_that_keeps_failing_is_degraded_until_it_succeeds_again()
    {
        _beats.Started("PaymentReconciliationJob", TimeSpan.FromSeconds(60), _clock.GetUtcNow());
        for (var i = 0; i < JobsHealthCheck.FailuresBeforeDegraded; i++)
        {
            _beats.Failed("PaymentReconciliationJob", _clock.GetUtcNow());
        }

        (await CheckAsync()).Description.Should().Contain("PaymentReconciliationJob failed 3 runs in a row");
        _beats.Completed("PaymentReconciliationJob", _clock.GetUtcNow());
        (await CheckAsync()).Status.Should().Be(HealthStatus.Healthy);
    }
}
