using System.Security.Cryptography;
using System.Text;
using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Payments;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Payments;

/// <summary>A booking paid with eSewa, from the form post to the payer's return and the re-check (Phase 6.5).</summary>
public sealed class EsewaFlowTests : IAsyncDisposable
{
    private const string Web = "https://events.example.test";
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private readonly FakeEsewa _esewa = new();
    private Guid _attendee;
    private Guid _eventId;
    private Guid _ticketId;
    private int _keys;

    public ValueTask DisposeAsync()
    {
        _esewa.Dispose();
        return _host.DisposeAsync();
    }

    private AppDbContext Db => _host.Get<AppDbContext>();

    private sealed class Env : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";

        public string ApplicationName { get; set; } = "EventFlow.Api";

        public string ContentRootPath { get; set; } = ".";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed record Services(PaymentService Payments, PaymentCallbackHandler Returns, PaymentReconciliation Reconciliation);

    private Services Build()
    {
        var options = Options.Create(new PaymentOptions
        {
            EnabledProviders = ["esewa"],
            Esewa = new EsewaOptions { ProductCode = EsewaOptions.UatProductCode, SecretKey = EsewaOptions.UatSecretKey },
        });
        var urls = Options.Create(new AppUrlOptions { WebBaseUrl = Web });
        var registry = new PaymentProviderRegistry([new EsewaPaymentProvider(_esewa, options, NullLogger<EsewaPaymentProvider>.Instance)], options, new Env());
        var store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        var refunds = new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance);
        var processor = new PaymentProcessor(Db, inventory, store, refunds, _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<PaymentProcessor>.Instance);
        return new Services(
            new PaymentService(Db, registry, processor, TestPlatformSettings.Defaults, _host.Clock, urls, NullLogger<PaymentService>.Instance),
            new PaymentCallbackHandler(Db, registry, processor, _host.Clock, urls, NullLogger<PaymentCallbackHandler>.Instance),
            new PaymentReconciliation(Db, registry, processor, refunds, _host.Clock, NullLogger<PaymentReconciliation>.Instance));
    }

    private async Task SetUpAsync()
    {
        await _host.SeedAsync();
        var organizer = (await _host.RegisterAsync("organizer@example.com")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        _attendee = (await _host.RegisterAsync("asha@example.com")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(organizer,
            EventDraftTests.Valid(categoryId: Technology) with { Venue = EventLocationTests.Venue() }, None);
        _ticketId = (await _host.Get<ITicketTypeService>().CreateAsync(organizer, e.Id, TicketTypeTests.Details("General", price: 500m, quantity: 20), None)).Id;
        await _host.Get<IOrganizerEventService>().PublishAsync(organizer, e.Id, None);
        _eventId = e.Id;
    }

    /// <summary>An unpaid booking of 2 places (NPR 1,000) and an eSewa payment started for it.</summary>
    private async Task<(BookingView Booking, PaymentView Payment)> StartedAsync(Services services)
    {
        var store = new FakeInventoryCounterStore(Db);
        var bookings = new BookingService(Db, _host.Get<IBookingPricingService>(),
            new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance), store, _host.Clock,
            TestPlatformSettings.Defaults, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
        var booking = (await bookings.CreateAsync(_attendee, new CreateBookingCommand(
            _eventId, $"checkout-esewa-{++_keys:0000}", [new SelectedLine(_ticketId, null, 2)], null), None)).Booking;
        var payment = await services.Payments.StartAsync(_attendee, booking.Id, "esewa", $"pay-esewa-{_keys:0000}", None);
        return (booking, payment);
    }

    /// <summary>What eSewa adds to success_url after a payment: Base64 JSON, signed with the merchant's key.</summary>
    private static ProviderCallback SuccessReturn(string uuid, string secret = EsewaOptions.UatSecretKey)
    {
        const string names = "transaction_code,status,total_amount,transaction_uuid,product_code,signed_field_names";
        var message = $"transaction_code=0LD5CEH,status=COMPLETE,total_amount=1,000.0,transaction_uuid={uuid},product_code=EPAYTEST,signed_field_names={names}";
        var signature = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(message)));
        var json = $$"""{"transaction_code":"0LD5CEH","status":"COMPLETE","total_amount":"1,000.0","transaction_uuid":"{{uuid}}","product_code":"EPAYTEST","signed_field_names":"{{names}}","signature":"{{signature}}"}""";
        return Query(new() { ["data"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(json)) });
    }

    private static ProviderCallback Query(Dictionary<string, string> query) =>
        new(query, new Dictionary<string, string>(), new Dictionary<string, string>(), null);

    private async Task<BookingStatus> BookingStatusAsync(Guid id) => (await Db.Bookings.AsNoTracking().SingleAsync(b => b.Id == id)).Status;

    private async Task<Payment> PaymentAsync(Guid id) => await Db.Payments.AsNoTracking().SingleAsync(p => p.Id == id);

    private async Task<InventoryCounts> TicketAsync() => (await Db.TicketTypes.AsNoTracking().SingleAsync(t => t.Id == _ticketId)).Counts;

    [Fact]
    public async Task Starting_gives_a_signed_form_whose_return_urls_lead_back_through_the_API()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);

        payment.Status.Should().Be(PaymentStatus.Pending);
        payment.IsSimulated.Should().BeFalse();
        var redirect = payment.Redirect!;
        redirect.Method.Should().Be("POST");
        redirect.Url.Should().Be(new Uri(EsewaOptions.UatFormUrl));
        redirect.Fields["transaction_uuid"].Should().Be(payment.Reference);
        redirect.Fields["total_amount"].Should().Be("1000");
        redirect.Fields["success_url"].Should().Be($"{Web}/api/v1/payments/return/esewa/{payment.Reference}");
        redirect.Fields["failure_url"].Should().Be($"{Web}/api/v1/payments/return/esewa/{payment.Reference}/failed");

        // The same click again shows the same form; reloading the payment shows it too, while it is open.
        (await services.Payments.StartAsync(_attendee, booking.Id, "esewa", $"pay-esewa-{_keys:0000}", None)).Redirect!.Fields
            .Should().Equal(redirect.Fields);
        (await services.Payments.GetMineAsync(_attendee, payment.Id, None)).Redirect!.Fields["signature"].Should().Be(redirect.Fields["signature"]);
    }

    [Fact]
    public async Task Paying_again_after_going_back_uses_a_new_transaction_uuid()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, first) = await StartedAsync(services);

        var second = await services.Payments.StartAsync(_attendee, booking.Id, "esewa", "pay-esewa-again", None);

        second.Id.Should().Be(first.Id, "still the same payment");
        second.Redirect!.Fields["transaction_uuid"].Should().Be($"{first.Reference}-2");
        second.Redirect.Fields["success_url"].Should().Be(first.Redirect!.Fields["success_url"]);
    }

    [Fact]
    public async Task Returning_from_eSewa_with_signed_data_confirms_after_the_status_check()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);
        _esewa.Set(payment.Reference, "COMPLETE", "0LD5CEH");

        var page = await services.Returns.HandleReturnAsync("esewa", payment.Reference, cancelled: false, SuccessReturn(payment.Reference), None);

        page.Should().Be(new Uri($"{Web}/bookings/{booking.Id}?payment={payment.Id}"));
        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.Confirmed);
        (await PaymentAsync(payment.Id)).Should().Match<Payment>(p => p.Status == PaymentStatus.Succeeded && p.ProviderTransactionId == "0LD5CEH");
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 2));
        _esewa.Requests.Should().ContainSingle("the data alone is never trusted: eSewa is asked");

        // Reloading the return page changes nothing and does not ask eSewa again.
        await services.Returns.HandleReturnAsync("esewa", payment.Reference, cancelled: false, SuccessReturn(payment.Reference), None);
        _esewa.Requests.Should().ContainSingle();
        (await Db.PaymentCallbackLog.AsNoTracking().Select(l => l.ProcessingStatus).ToListAsync())
            .Should().BeEquivalentTo([CallbackProcessingStatus.Processed, CallbackProcessingStatus.Duplicate]);
    }

    [Fact]
    public async Task Signed_data_that_eSewa_does_not_confirm_changes_nothing()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);
        _esewa.Set(payment.Reference, "PENDING");

        await services.Returns.HandleReturnAsync("esewa", payment.Reference, cancelled: false, SuccessReturn(payment.Reference), None);

        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.PendingPayment);
        (await PaymentAsync(payment.Id)).Status.Should().Be(PaymentStatus.Pending);
    }

    [Fact]
    public async Task A_forged_return_is_rejected_and_the_payer_still_lands_on_their_booking()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);
        _esewa.Set(payment.Reference, "COMPLETE", "0LD5CEH"); // even if eSewa would say paid, a forgery is not processed

        var page = await services.Returns.HandleReturnAsync("esewa", payment.Reference, cancelled: false,
            SuccessReturn(payment.Reference, secret: "guessed-secret"), None);

        page.Should().Be(new Uri($"{Web}/bookings/{booking.Id}?payment={payment.Id}"));
        _esewa.Requests.Should().BeEmpty();
        (await PaymentAsync(payment.Id)).Status.Should().Be(PaymentStatus.Pending);
        (await Db.PaymentCallbackLog.AsNoTracking().SingleAsync()).ProcessingStatus.Should().Be(CallbackProcessingStatus.Rejected);

        var garbage = await services.Returns.HandleReturnAsync("esewa", payment.Reference, cancelled: false, Query(new() { ["data"] = "%%%" }), None);
        garbage.Should().Be(page);
    }

    [Fact]
    public async Task The_failure_return_sends_the_payer_back_without_changing_anything()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);

        var page = await services.Returns.HandleReturnAsync("esewa", payment.Reference, cancelled: true, Query([]), None);

        page.Should().Be(new Uri($"{Web}/bookings/{booking.Id}?payment={payment.Id}&cancelled=1"));
        (await PaymentAsync(payment.Id)).Status.Should().Be(PaymentStatus.Pending, "eSewa also uses failure_url for unfinished payments");
        (await Db.PaymentCallbackLog.AnyAsync()).Should().BeFalse();
        _esewa.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("esewa", "EFP-NOSUCHPAY234")]
    [InlineData("simulated", null)] // a real reference, but another provider
    [InlineData("esewa", "")]
    public async Task A_return_for_an_unknown_payment_goes_to_the_bookings_list(string provider, string? reference)
    {
        await SetUpAsync();
        var services = Build();
        var (_, payment) = await StartedAsync(services);

        var page = await services.Returns.HandleReturnAsync(provider, reference ?? payment.Reference, cancelled: false, Query([]), None);

        page.Should().Be(new Uri($"{Web}/bookings"));
    }

    [Fact]
    public async Task Money_paid_in_an_older_tab_is_found_when_the_payer_checks()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);
        await services.Payments.StartAsync(_attendee, booking.Id, "esewa", "pay-esewa-again", None);
        _esewa.Set(payment.Reference, "COMPLETE", "0LD5CEH"); // the first tab was paid; the second never finished

        var checkedPayment = await services.Payments.VerifyMineAsync(_attendee, payment.Id, None);

        checkedPayment.Status.Should().Be(PaymentStatus.Succeeded);
        checkedPayment.BookingStatus.Should().Be(BookingStatus.Confirmed);
    }

    [Fact]
    public async Task The_re_check_settles_payments_whose_payer_never_came_back()
    {
        await SetUpAsync();
        var services = Build();
        var (paidBooking, paid) = await StartedAsync(services);
        var (_, abandoned) = await StartedAsync(services);
        _esewa.Set(paid.Reference, "COMPLETE", "0LD5CEH");
        // The abandoned one's eSewa session expired: NOT_FOUND.

        _host.Clock.Now = _host.Clock.Now.Add(PaymentReconciliation.MinAge);
        (await services.Reconciliation.RecheckOpenPaymentsAsync(10, None)).Should().Be(2);

        (await BookingStatusAsync(paidBooking.Id)).Should().Be(BookingStatus.Confirmed);
        (await PaymentAsync(abandoned.Id)).Should().Match<Payment>(p => p.Status == PaymentStatus.Cancelled && p.FailureCode == "ESEWA_NOT_FOUND");
    }

    [Fact]
    public async Task While_eSewa_is_unreachable_the_payment_waits_to_be_checked_again()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);
        _esewa.Unreachable = true;

        var view = await services.Payments.VerifyMineAsync(_attendee, payment.Id, None);

        view.Status.Should().Be(PaymentStatus.VerificationFailed);
        view.BookingStatus.Should().Be(BookingStatus.PendingPayment);

        _esewa.Unreachable = false;
        _esewa.Set(payment.Reference, "COMPLETE", "0LD5CEH");
        (await services.Payments.VerifyMineAsync(_attendee, payment.Id, None)).BookingStatus.Should().Be(BookingStatus.Confirmed);
    }
}
