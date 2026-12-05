using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Jobs;

/// <summary>
/// Runs one <see cref="IScheduledJob"/> every <c>interval</c>, each run in its own DI scope (its own
/// DbContext). Backlogs are drained by running again at once while the job reports more work. A failed
/// run is logged and tried again on the next tick; it never stops the host.
/// </summary>
public sealed class ScheduledJobRunner<TJob> : BackgroundService
    where TJob : class, IScheduledJob
{
    /// <summary>Guards against a job that always reports more work spinning forever.</summary>
    public const int MaxBatchesPerTick = 50;

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _interval;
    private readonly ILogger<ScheduledJobRunner<TJob>> _logger;
    private readonly JobHeartbeats? _heartbeats;

    public ScheduledJobRunner(
        IServiceScopeFactory scopes, TimeProvider clock, TimeSpan interval, ILogger<ScheduledJobRunner<TJob>> logger, JobHeartbeats? heartbeats = null)
    {
        _heartbeats = heartbeats;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);
        _scopes = scopes;
        _clock = clock;
        _interval = interval;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Background job {Job} running every {Seconds}s", typeof(TJob).Name, _interval.TotalSeconds);
        _heartbeats?.Started(typeof(TJob).Name, _interval, _clock.GetUtcNow());
        using var timer = new PeriodicTimer(_interval, _clock);
        do
        {
            await RunTickAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>One tick: batches until the job reports no more work (or the guard is reached). Returns the batch count.</summary>
    public async Task<int> RunTickAsync(CancellationToken cancellationToken)
    {
        var batches = 0;
        while (batches < MaxBatchesPerTick && !cancellationToken.IsCancellationRequested)
        {
            batches++;
            if (!await RunBatchAsync(cancellationToken))
            {
                break;
            }
        }
        return batches;
    }

    private async Task<bool> RunBatchAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var more = await scope.ServiceProvider.GetRequiredService<TJob>().RunOnceAsync(cancellationToken);
            _heartbeats?.Completed(typeof(TJob).Name, _clock.GetUtcNow());
            return more;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false; // shutting down
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Background job {Job} failed; it runs again on the next tick", typeof(TJob).Name);
            _heartbeats?.Failed(typeof(TJob).Name, _clock.GetUtcNow());
            return false;
        }
    }
}
