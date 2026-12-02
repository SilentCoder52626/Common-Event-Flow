using EventFlow.Application.Admin;
using EventFlow.Application.Bookings;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Payments;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Admin;

/// <summary>
/// Configuration with the administrators' values on top (FR-ADM-09). Read from the database each time
/// (one small row), so every API instance agrees the moment a change is saved.
/// </summary>
public sealed class PlatformSettingsService : IPlatformSettings, IPlatformSettingsService
{
    private readonly AppDbContext _db;
    private readonly IPaymentProviderRegistry _providers;
    private readonly IAuditTrail _audit;
    private readonly TimeProvider _clock;
    private readonly BookingOptions _booking;
    private readonly PricingOptions _pricing;
    private readonly CurrencyOptions _currencies;
    private readonly ILogger<PlatformSettingsService> _logger;

    public PlatformSettingsService(
        AppDbContext db, IPaymentProviderRegistry providers, IAuditTrail audit, TimeProvider clock, IOptions<BookingOptions> booking,
        IOptions<PricingOptions> pricing, IOptions<CurrencyOptions> currencies, ILogger<PlatformSettingsService> logger)
    {
        _db = db;
        _providers = providers;
        _audit = audit;
        _clock = clock;
        _booking = booking.Value;
        _pricing = pricing.Value;
        _currencies = currencies.Value;
        _logger = logger;
    }

    public async Task<EffectivePlatformSettings> CurrentAsync(CancellationToken cancellationToken)
    {
        var record = await _db.PlatformSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return Effective(record);
    }

    public async Task<PlatformSettingsView> GetAsync(CancellationToken cancellationToken) =>
        await ViewAsync(await _db.PlatformSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken), cancellationToken);

    public async Task<PlatformSettingsView> UpdateAsync(
        Guid adminUserId, PlatformSettingsChange change, string? reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        var paused = Validate(change);
        var why = AdminReason.Require(reason);

        var record = await _db.PlatformSettings.SingleOrDefaultAsync(cancellationToken);
        if (record is null)
        {
            record = new PlatformSettingsRecord();
            _db.PlatformSettings.Add(record);
        }
        var before = Snapshot(record);
        record.ReservationMinutes = change.ReservationMinutes;
        record.MaxPlacesPerUserPerEvent = change.MaxPlacesPerUserPerEvent;
        record.PausedProviders = string.Join(',', paused);
        var (changedBefore, changedAfter) = AuditDiff.Changes(before, Snapshot(record));
        if (changedAfter is null)
        {
            throw new DomainException(ErrorCodes.Conflict, "These are already the settings.", ErrorType.Conflict);
        }
        record.UpdatedAtUtc = _clock.GetUtcNow();
        record.UpdatedByUserId = adminUserId;
        changedAfter["reason"] = why;
        _audit.Record(AuditActions.PlatformSettingsChanged, "PlatformSettings", PlatformSettingsRecord.AuditEntityId, changedBefore, changedAfter);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (_db.ChangeTracker.Entries<PlatformSettingsRecord>().Any())
        {
            // Two administrators saved at once (a stale stamp, or both inserting the first row).
            throw new DomainException(ErrorCodes.StaleVersion,
                "Someone else changed the settings at the same moment. Reload them and try again.", ErrorType.Conflict);
        }
        _logger.LogInformation("Administrator {AdminId} changed platform settings: {Changes}", adminUserId, string.Join(", ", changedAfter.Keys));
        return await ViewAsync(record, cancellationToken);
    }

    /// <summary>The paused codes, cleaned; or a validation error naming every bad field.</summary>
    private List<string> Validate(PlatformSettingsChange change)
    {
        var errors = new Dictionary<string, string[]>();
        if (change.ReservationMinutes is < 1 or > BookingOptions.MaxReservationMinutes)
        {
            errors["reservationMinutes"] = [$"Between 1 and {BookingOptions.MaxReservationMinutes} minutes, or empty for the configured {_booking.ReservationMinutes}."];
        }
        if (change.MaxPlacesPerUserPerEvent is < 1 or > BookingOptions.MaxPlacesPerUserLimit)
        {
            errors["maxPlacesPerUserPerEvent"] = [$"Between 1 and {BookingOptions.MaxPlacesPerUserLimit}, or empty for the configured {_booking.MaxPlacesPerUserPerEvent}."];
        }
        var codes = (change.PausedProviders ?? []).Select(c => c?.Trim().ToLowerInvariant() ?? string.Empty)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var known = _providers.Enabled.Select(p => p.Code).ToHashSet(StringComparer.Ordinal);
        var unknown = codes.Where(c => !known.Contains(c)).ToList();
        if (unknown.Count > 0)
        {
            errors["pausedProviders"] = [$"Only providers enabled in configuration can be paused ({string.Join(", ", known.Order(StringComparer.Ordinal))}); not {string.Join(", ", unknown.Select(u => $"'{u}'"))}."];
        }
        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "Some settings are out of range.", ErrorType.Validation, errors);
        }
        return codes;
    }

    private EffectivePlatformSettings Effective(PlatformSettingsRecord? record) => new(
        record?.ReservationMinutes ?? _booking.ReservationMinutes,
        record?.MaxPlacesPerUserPerEvent ?? _booking.MaxPlacesPerUserPerEvent,
        record?.PausedProviderCodes() ?? new HashSet<string>(StringComparer.Ordinal));

    private async Task<PlatformSettingsView> ViewAsync(PlatformSettingsRecord? record, CancellationToken cancellationToken)
    {
        var effective = Effective(record);
        var updatedBy = record?.UpdatedByUserId is { } by
            ? await _db.Users.AsNoTracking().Where(u => u.Id == by).Select(u => u.Name).SingleOrDefaultAsync(cancellationToken)
            : null;
        return new PlatformSettingsView(
            new AdjustableSetting(effective.ReservationMinutes, _booking.ReservationMinutes, record?.ReservationMinutes, 1, BookingOptions.MaxReservationMinutes),
            new AdjustableSetting(effective.MaxPlacesPerUserPerEvent, _booking.MaxPlacesPerUserPerEvent, record?.MaxPlacesPerUserPerEvent, 1, BookingOptions.MaxPlacesPerUserLimit),
            _providers.Enabled
                .Select(p => new ProviderSetting(p.Code, p.Capabilities.DisplayName, p.Capabilities.IsSimulated, effective.PausedProviders.Contains(p.Code)))
                .ToList(),
            _pricing.PlatformFeePercent,
            new Dictionary<string, decimal>(_pricing.PlatformFixedFee, StringComparer.Ordinal),
            _pricing.TaxPercent,
            _currencies.EffectiveCurrencies(),
            record?.UpdatedAtUtc,
            updatedBy);
    }

    private static Dictionary<string, object?> Snapshot(PlatformSettingsRecord r) => new()
    {
        ["reservationMinutes"] = r.ReservationMinutes,
        ["maxPlacesPerUserPerEvent"] = r.MaxPlacesPerUserPerEvent,
        ["pausedProviders"] = r.PausedProviders,
    };
}
