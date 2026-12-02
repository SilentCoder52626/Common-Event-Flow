using EventFlow.Application.Admin;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>Fixed platform settings: configuration's defaults, no overrides, nothing paused.</summary>
public sealed class TestPlatformSettings : IPlatformSettings
{
    public static TestPlatformSettings Defaults => new();

    public int ReservationMinutes { get; init; } = 15;

    public int MaxPlacesPerUserPerEvent { get; init; } = 100;

    public Task<EffectivePlatformSettings> CurrentAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new EffectivePlatformSettings(ReservationMinutes, MaxPlacesPerUserPerEvent, new HashSet<string>()));
}
