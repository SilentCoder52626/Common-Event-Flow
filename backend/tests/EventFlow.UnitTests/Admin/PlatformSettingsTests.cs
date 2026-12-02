using EventFlow.Application.Admin;
using EventFlow.Application.Bookings;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Payments;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Admin;
using EventFlow.Infrastructure.Audit;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Admin;

/// <summary>Platform settings an administrator may change, layered over configuration (Phase 9.5, FR-ADM-09).</summary>
public sealed class PlatformSettingsTests : IAsyncDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;
    private const string Reason = "Festival weekend: payers need longer at checkout.";

    private readonly IdentityTestHost _host = new();
    private AdminWorld _world = null!;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private PlatformSettingsService Settings(AdminWorld world) => new(
        Db, world.Registry, _host.Get<IAuditTrail>(), _host.Clock,
        Options.Create(new BookingOptions { ReservationMinutes = 15, MaxPlacesPerUserPerEvent = 10 }),
        Options.Create(new PricingOptions { PlatformFeePercent = 2.5m, TaxPercent = 13m }),
        Options.Create(new CurrencyOptions()), NullLogger<PlatformSettingsService>.Instance);

    private PlatformSettingsService Service => Settings(_world);

    /// <summary>Bookings and payments in the world read these same settings.</summary>
    private async Task SetUpAsync()
    {
        _world = await AdminWorld.CreateAsync(_host, Settings);
        _host.CurrentUser.UserId = _world.Admin;
    }

    private static async Task<DomainException> FailsAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    private Task<PlatformSettingsView> ChangeAsync(int? minutes = null, int? places = null, params string[] paused) =>
        Service.UpdateAsync(_world.Admin, new PlatformSettingsChange(minutes, places, paused), Reason, None);

    [Fact]
    public async Task With_nothing_changed_configuration_is_in_force()
    {
        await SetUpAsync();

        var view = await Service.GetAsync(None);

        view.ReservationMinutes.Should().Be(new AdjustableSetting(15, 15, null, 1, BookingOptions.MaxReservationMinutes));
        view.MaxPlacesPerUserPerEvent.Should().Be(new AdjustableSetting(10, 10, null, 1, BookingOptions.MaxPlacesPerUserLimit));
        view.Providers.Should().Equal(new ProviderSetting("simulated", "Simulated payment (test money)", true, false));
        view.Should().Match<PlatformSettingsView>(v => v.PlatformFeePercent == 2.5m && v.TaxPercent == 13m && v.UpdatedAtUtc == null && v.UpdatedByName == null);
        view.Currencies.Should().Equal("NPR");
        (await Service.CurrentAsync(None)).Should().Match<EffectivePlatformSettings>(s =>
            s.ReservationHold == TimeSpan.FromMinutes(15) && s.MaxPlacesPerUserPerEvent == 10 && s.PausedProviders.Count == 0);
    }

    [Fact]
    public async Task A_change_is_saved_shown_with_who_made_it_and_audited_with_the_reason()
    {
        await SetUpAsync();

        var view = await ChangeAsync(30, 4, " Simulated ");

        view.ReservationMinutes.Should().Be(new AdjustableSetting(30, 15, 30, 1, BookingOptions.MaxReservationMinutes));
        view.MaxPlacesPerUserPerEvent.Value.Should().Be(4);
        view.Providers.Should().ContainSingle().Which.Paused.Should().BeTrue();
        view.Should().Match<PlatformSettingsView>(v => v.UpdatedAtUtc == _host.Clock.GetUtcNow() && v.UpdatedByName == "Mira Admin");
        var entry = await Db.AuditLog.AsNoTracking().SingleAsync(a => a.Action == AuditActions.PlatformSettingsChanged);
        entry.Should().Match<AuditEntry>(a => a.EntityType == "PlatformSettings" && a.ActorUserId == _world.Admin);
        entry.AfterJson.Should().Contain("\"reservationMinutes\":30").And.Contain("\"pausedProviders\":\"simulated\"").And.Contain(Reason);
    }

    [Fact]
    public async Task Clearing_an_override_returns_to_configuration_and_the_same_settings_twice_is_a_conflict()
    {
        await SetUpAsync();
        await ChangeAsync(30);

        (await FailsAsync(() => ChangeAsync(30))).Code.Should().Be(ErrorCodes.Conflict);
        var view = await ChangeAsync();

        view.ReservationMinutes.Should().Be(new AdjustableSetting(15, 15, null, 1, BookingOptions.MaxReservationMinutes));
        (await Db.AuditLog.CountAsync(a => a.Action == AuditActions.PlatformSettingsChanged)).Should().Be(2);
    }

    [Fact]
    public async Task Out_of_range_values_unknown_providers_and_a_missing_reason_are_refused()
    {
        await SetUpAsync();

        var bad = await FailsAsync(() => ChangeAsync(BookingOptions.MaxReservationMinutes + 1, 0, "esewa"));
        var reason = await FailsAsync(() => Service.UpdateAsync(_world.Admin, new PlatformSettingsChange(30, null, []), "busy", None));

        bad.Errors.Keys.Should().BeEquivalentTo("reservationMinutes", "maxPlacesPerUserPerEvent", "pausedProviders");
        bad.Errors["pausedProviders"].Single().Should().Contain("'esewa'").And.Contain("(simulated)");
        reason.Errors.Should().ContainKey("reason");
        (await Db.PlatformSettings.AnyAsync()).Should().BeFalse();
    }

    // ---- What the settings change --------------------------------------------------------------------

    [Fact]
    public async Task A_paused_provider_is_not_offered_and_cannot_start_new_payments()
    {
        await SetUpAsync();
        var booking = await _world.BookAsync(_world.Asha);
        var started = await _world.StartAsync(_world.Asha, booking);

        await ChangeAsync(paused: "simulated");

        (await _world.Payments.MethodsAsync(None)).Should().BeEmpty();
        var other = await _world.BookAsync(_world.Bikash, other: true);
        (await FailsAsync(() => _world.StartAsync(_world.Bikash, other))).Code.Should().Be(ErrorCodes.PaymentProviderUnavailable);
        await _world.Gateway.CompleteAsync(started.Reference, SimulatedChoice.Pay, null, None);
        (await _world.Payments.VerifyMineAsync(_world.Asha, started.Id, None)).Status.Should().Be(PaymentStatus.Succeeded,
            "a payment already started still completes");

        await ChangeAsync();
        (await _world.Payments.MethodsAsync(None)).Should().ContainSingle();
    }

    [Fact]
    public async Task New_bookings_use_the_adjusted_hold_and_cap()
    {
        await SetUpAsync();
        await ChangeAsync(45, 3);

        var booking = await _world.BookAsync(_world.Asha, 3);

        (booking.ExpiresAtUtc - _host.Clock.GetUtcNow()).Should().Be(TimeSpan.FromMinutes(45));
        (await FailsAsync(() => _world.BookAsync(_world.Asha, 1))).Errors["lines"].Should().Equal(
            "One person can hold at most 3 places at this event; you already have 3.");
    }
}
