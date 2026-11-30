using EventFlow.Application.Bookings;
using EventFlow.Infrastructure.Jobs;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Jobs;

public class ScheduledJobRunnerTests
{
    /// <summary>Reports more work <see cref="MoreBatches"/> times, then none; can be told to fail.</summary>
    private sealed class CountingJob : IScheduledJob
    {
        public static int Runs;
        public static int MoreBatches;
        public static bool Fail;

        public Task<bool> RunOnceAsync(CancellationToken cancellationToken)
        {
            Runs++;
            if (Fail)
            {
                throw new InvalidOperationException("Database unavailable.");
            }
            return Task.FromResult(MoreBatches-- > 0);
        }
    }

    private static ScheduledJobRunner<CountingJob> Runner()
    {
        var services = new ServiceCollection().AddScoped<CountingJob>().BuildServiceProvider();
        return new ScheduledJobRunner<CountingJob>(
            services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, TimeSpan.FromSeconds(30),
            NullLogger<ScheduledJobRunner<CountingJob>>.Instance);
    }

    private static void Reset(int moreBatches = 0, bool fail = false)
    {
        CountingJob.Runs = 0;
        CountingJob.MoreBatches = moreBatches;
        CountingJob.Fail = fail;
    }

    [Fact]
    public async Task A_backlog_is_drained_in_one_tick_and_a_guard_stops_endless_work()
    {
        Reset(moreBatches: 3);
        (await Runner().RunTickAsync(CancellationToken.None)).Should().Be(4, "three full batches, then one that finished the backlog");

        Reset(moreBatches: int.MaxValue);
        (await Runner().RunTickAsync(CancellationToken.None)).Should().Be(ScheduledJobRunner<CountingJob>.MaxBatchesPerTick);
    }

    [Fact]
    public async Task A_failing_run_is_contained_and_the_next_tick_runs_again()
    {
        Reset(fail: true);
        var runner = Runner();

        await runner.Invoking(r => r.RunTickAsync(CancellationToken.None)).Should().NotThrowAsync();
        CountingJob.Fail = false;
        await runner.RunTickAsync(CancellationToken.None);

        CountingJob.Runs.Should().Be(2);
    }

    [Fact]
    public async Task The_expiry_job_asks_for_more_only_after_a_full_batch()
    {
        var options = Options.Create(new JobOptions { ReservationExpiry = { BatchSize = 3 } });

        (await new ReservationExpiryJob(new FixedExpiry(3), options).RunOnceAsync(CancellationToken.None)).Should().BeTrue();
        (await new ReservationExpiryJob(new FixedExpiry(2), options).RunOnceAsync(CancellationToken.None)).Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 100, "IntervalSeconds")]
    [InlineData(30, 0, "BatchSize")]
    [InlineData(30, 5000, "BatchSize")]
    public void Wrong_job_settings_stop_the_app_from_starting(int interval, int batch, string named)
    {
        var result = new JobOptionsValidator().Validate(null, new JobOptions
        {
            ReservationExpiry = new ReservationExpiryJobOptions { IntervalSeconds = interval, BatchSize = batch },
        });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain(named);
    }

    [Fact]
    public void Wrong_payment_recheck_settings_stop_the_app_from_starting()
    {
        var result = new JobOptionsValidator().Validate(null, new JobOptions
        {
            PaymentReconciliation = new PaymentReconciliationJobOptions { IntervalSeconds = 1, BatchSize = 0 },
        });

        result.FailureMessage.Should().Contain("PaymentReconciliation:IntervalSeconds").And.Contain("PaymentReconciliation:BatchSize");
        new JobOptionsValidator().Validate(null, new JobOptions()).Succeeded.Should().BeTrue();
    }

    private sealed class FixedExpiry(int expired) : IReservationExpiryService
    {
        public Task<int> ExpireDueAsync(int batchSize, CancellationToken cancellationToken) => Task.FromResult(expired);
    }
}
