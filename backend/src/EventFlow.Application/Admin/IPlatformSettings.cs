namespace EventFlow.Application.Admin;

/// <summary>
/// Settings an administrator may change while the platform runs (FR-ADM-09), layered over deployment
/// configuration. Money (fees, tax, currencies) and secrets stay in configuration.
/// </summary>
public interface IPlatformSettings
{
    /// <summary>The settings in force now: an administrator's value where set, else configuration's.</summary>
    Task<EffectivePlatformSettings> CurrentAsync(CancellationToken cancellationToken);
}

/// <param name="ReservationMinutes">How long unpaid places are held.</param>
/// <param name="MaxPlacesPerUserPerEvent">One person's places at one event, across their active bookings.</param>
/// <param name="PausedProviders">Configured providers an administrator paused: no new payments start with them.</param>
public sealed record EffectivePlatformSettings(int ReservationMinutes, int MaxPlacesPerUserPerEvent, IReadOnlySet<string> PausedProviders)
{
    public TimeSpan ReservationHold => TimeSpan.FromMinutes(ReservationMinutes);
}

/// <summary>Viewing and changing platform settings (administrators).</summary>
public interface IPlatformSettingsService
{
    Task<PlatformSettingsView> GetAsync(CancellationToken cancellationToken);

    /// <summary>Replaces the administrator's values (null: use configuration's) with a reason; audited.</summary>
    Task<PlatformSettingsView> UpdateAsync(Guid adminUserId, PlatformSettingsChange change, string? reason, CancellationToken cancellationToken);
}

/// <param name="ReservationMinutes">How long unpaid places are held; null to use configuration's.</param>
/// <param name="MaxPlacesPerUserPerEvent">One person's places at one event; null to use configuration's.</param>
/// <param name="PausedProviders">Provider codes to pause; empty for none.</param>
public sealed record PlatformSettingsChange(int? ReservationMinutes, int? MaxPlacesPerUserPerEvent, IReadOnlyList<string> PausedProviders);

/// <summary>Each adjustable setting: what is in force, what configuration says, and the administrator's value if any.</summary>
public sealed record AdjustableSetting(int Value, int Configured, int? Override, int Min, int Max);

public sealed record ProviderSetting(string Code, string Name, bool IsSimulated, bool Paused);

public sealed record PlatformSettingsView(
    AdjustableSetting ReservationMinutes,
    AdjustableSetting MaxPlacesPerUserPerEvent,
    IReadOnlyList<ProviderSetting> Providers,
    // Read only: set in deployment configuration.
    decimal PlatformFeePercent,
    IReadOnlyDictionary<string, decimal> PlatformFixedFee,
    decimal TaxPercent,
    IReadOnlyList<string> Currencies,
    DateTimeOffset? UpdatedAtUtc,
    string? UpdatedByName);
