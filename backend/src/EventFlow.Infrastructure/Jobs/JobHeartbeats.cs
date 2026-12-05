using System.Collections.Concurrent;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EventFlow.Infrastructure.Jobs;

/// <summary>When each background job last finished a run, and how many runs in a row have failed.</summary>
public sealed class JobHeartbeats
{
    private readonly ConcurrentDictionary<string, Beat> _beats = new(StringComparer.Ordinal);

    public sealed record Beat(TimeSpan Interval, DateTimeOffset StartedAtUtc, DateTimeOffset? LastCompletedAtUtc, int ConsecutiveFailures);

    public void Started(string job, TimeSpan interval, DateTimeOffset now) =>
        _beats.AddOrUpdate(job, _ => new Beat(interval, now, null, 0), (_, b) => b with { Interval = interval });

    public void Completed(string job, DateTimeOffset now) =>
        _beats.AddOrUpdate(job, _ => new Beat(TimeSpan.Zero, now, now, 0), (_, b) => b with { LastCompletedAtUtc = now, ConsecutiveFailures = 0 });

    public void Failed(string job, DateTimeOffset now) =>
        _beats.AddOrUpdate(job, _ => new Beat(TimeSpan.Zero, now, null, 1), (_, b) => b with { ConsecutiveFailures = b.ConsecutiveFailures + 1 });

    public IReadOnlyDictionary<string, Beat> Snapshot() => new Dictionary<string, Beat>(_beats, StringComparer.Ordinal);
}

/// <summary>
/// Degraded (not Unhealthy) when a background job has stalled or keeps failing: unpaid holds would
/// not be released and emails not sent, so a person should look, but the instance still serves
/// requests and must not be taken out of rotation for it.
/// </summary>
public sealed class JobsHealthCheck : IHealthCheck
{
    public const int FailuresBeforeDegraded = 3;
    public static readonly TimeSpan MinimumGrace = TimeSpan.FromMinutes(2);

    private readonly JobHeartbeats _heartbeats;
    private readonly TimeProvider _clock;

    public JobsHealthCheck(JobHeartbeats heartbeats, TimeProvider clock)
    {
        _heartbeats = heartbeats;
        _clock = clock;
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow();
        var problems = new List<string>();
        foreach (var (job, beat) in _heartbeats.Snapshot())
        {
            var grace = beat.Interval * 3 > MinimumGrace ? beat.Interval * 3 : MinimumGrace;
            var since = beat.LastCompletedAtUtc ?? beat.StartedAtUtc;
            if (now - since > grace)
            {
                problems.Add($"{job} has not completed a run for {(int)(now - since).TotalSeconds}s");
            }
            else if (beat.ConsecutiveFailures >= FailuresBeforeDegraded)
            {
                problems.Add($"{job} failed {beat.ConsecutiveFailures} runs in a row");
            }
        }
        return Task.FromResult(problems.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded(string.Join("; ", problems)));
    }
}
