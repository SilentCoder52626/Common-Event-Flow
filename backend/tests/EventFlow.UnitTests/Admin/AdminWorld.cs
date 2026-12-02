using EventFlow.Application.Admin;
using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Payments;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Admin;

/// <summary>
/// A published paid event with the real booking, payment and refund services wired up, for the
/// administrator's lookups. Bookings and payments read the settings given to CreateAsync.
/// </summary>
internal sealed class AdminWorld
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly IdentityTestHost _host;
    private int _keys;

    private AdminWorld(IdentityTestHost host, IPlatformSettings settings)
    {
        _host = host;
        Gateway = new SimulatedPaymentProvider(host.Get<IDistributedCache>(),
            Options.Create(new AppUrlOptions { WebBaseUrl = TestNotifications.Web }), Options.Create(new PaymentOptions()));
        Registry = new PaymentProviderRegistry([Gateway], Options.Create(new PaymentOptions { EnabledProviders = ["simulated"] }), new TestHostEnvironment());
        var store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, store, host.Clock, NullLogger<InventoryReservationService>.Instance);
        var refunds = new RefundService(Db, Registry, host.Clock, TestNotifications.For(host), NullLogger<RefundService>.Instance);
        var processor = new PaymentProcessor(Db, inventory, store, refunds, host.Clock, TestTickets.Issuer(Db), TestNotifications.For(host), NullLogger<PaymentProcessor>.Instance);
        Bookings = new BookingService(Db, host.Get<IBookingPricingService>(), inventory, store, host.Clock, settings,
            TestTickets.Issuer(Db), TestNotifications.For(host), NullLogger<BookingService>.Instance);
        Payments = new PaymentService(Db, Registry, processor, settings, host.Clock,
            Options.Create(new AppUrlOptions { WebBaseUrl = TestNotifications.Web }), NullLogger<PaymentService>.Instance);
        Refunds = new RefundManagementService(Db, refunds, host.Get<IEventAccessGuard>(), host.Get<IAuditTrail>(), host.Clock, NullLogger<RefundManagementService>.Instance);
    }

    public SimulatedPaymentProvider Gateway { get; }

    public PaymentProviderRegistry Registry { get; }

    public BookingService Bookings { get; }

    public PaymentService Payments { get; }

    public RefundManagementService Refunds { get; }

    public Guid Owner { get; private set; }

    public Guid Admin { get; private set; }

    public Guid Asha { get; private set; }

    public Guid Bikash { get; private set; }

    public Guid EventId { get; private set; }

    public Guid OtherEventId { get; private set; }

    public Guid TicketId { get; private set; }

    public Guid OtherTicketId { get; private set; }

    private AppDbContext Db => _host.Get<AppDbContext>();

    /// <summary>
    /// "Kathmandu Design Sprint" (General, NPR 500) and "Pokhara Product Day" (Entry, NPR 300), both
    /// by Kiran; Asha and Bikash can book; Mira is the administrator.
    /// </summary>
    public static async Task<AdminWorld> CreateAsync(IdentityTestHost host, Func<AdminWorld, IPlatformSettings>? settings = null)
    {
        await host.SeedAsync();
        var holder = new SettingsHolder();
        var world = new AdminWorld(host, holder);
        holder.Inner = settings?.Invoke(world) ?? TestPlatformSettings.Defaults;
        world.Owner = (await host.RegisterAsync("organizer@example.com", name: "Kiran Shrestha")).Id;
        world.Admin = (await host.RegisterAsync("admin@example.com", name: "Mira Admin")).Id;
        world.Asha = (await host.RegisterAsync("asha@example.com")).Id;
        world.Bikash = (await host.RegisterAsync("bikash@example.com", name: "Bikash Thapa")).Id;
        await host.Get<IOrganizerProfileService>().CreateAsync(world.Owner, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        (world.EventId, world.TicketId) = await world.PublishAsync("Kathmandu Design Sprint", "General", 500m);
        (world.OtherEventId, world.OtherTicketId) = await world.PublishAsync("Pokhara Product Day", "Entry", 300m);
        return world;
    }

    private async Task<(Guid Event, Guid Ticket)> PublishAsync(string title, string ticket, decimal price)
    {
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(Owner,
            EventDraftTests.Valid(title: title, categoryId: Technology) with { Venue = EventLocationTests.Venue() }, None);
        var t = await _host.Get<ITicketTypeService>().CreateAsync(Owner, e.Id, TicketTypeTests.Details(ticket, price: price, quantity: 20), None);
        await _host.Get<IOrganizerEventService>().PublishAsync(Owner, e.Id, None);
        return (e.Id, t.Id);
    }

    public async Task<BookingView> BookAsync(Guid user, int places = 1, bool other = false) =>
        (await Bookings.CreateAsync(user, new CreateBookingCommand(
            other ? OtherEventId : EventId, $"checkout-admin-{++_keys:0000}", [new SelectedLine(other ? OtherTicketId : TicketId, null, places)], null), None)).Booking;

    public Task<PaymentView> StartAsync(Guid user, BookingView booking) =>
        Payments.StartAsync(user, booking.Id, "simulated", $"pay-admin-{++_keys:0000}", None);

    public async Task<PaymentView> PayAsync(Guid user, BookingView booking)
    {
        var p = await StartAsync(user, booking);
        await Gateway.CompleteAsync(p.Reference, SimulatedChoice.Pay, null, None);
        return await Payments.VerifyMineAsync(user, p.Id, None);
    }

    /// <summary>Lets the settings be chosen after the services that read them exist.</summary>
    private sealed class SettingsHolder : IPlatformSettings
    {
        public IPlatformSettings Inner { get; set; } = TestPlatformSettings.Defaults;

        public Task<EffectivePlatformSettings> CurrentAsync(CancellationToken cancellationToken) => Inner.CurrentAsync(cancellationToken);
    }
}
