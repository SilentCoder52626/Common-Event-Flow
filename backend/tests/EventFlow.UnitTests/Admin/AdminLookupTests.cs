using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Admin;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.UnitTests.Admin;

/// <summary>Finding bookings and payments, and the refund and reconciliation monitor (Phase 9.5, FR-ADM-05).</summary>
public sealed class AdminLookupTests : IAsyncDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;
    private const string Reason = "Attendee could not travel; goodwill refund.";

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private AdminBookingService Bookings => new(Db);

    private AdminPaymentService Payments => new(Db, _host.Clock);

    private static async Task<DomainException> FailsAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    private async Task<string[]> FindBookingsAsync(string? search = null, BookingStatus? status = null, Guid? eventId = null) =>
        (await Bookings.SearchAsync(new AdminBookingQuery(search, status, eventId), new PageRequest(), None)).Items.Select(b => b.Number).ToArray();

    private async Task<string[]> FindPaymentsAsync(string? search = null, PaymentStatus? status = null, string? provider = null) =>
        (await Payments.SearchAsync(new AdminPaymentQuery(search, status, provider), new PageRequest(), None)).Items.Select(p => p.Reference).ToArray();

    /// <summary>Test data only: puts a row in a state that is slow or hard to reach through the flows.</summary>
    private async Task SetAsync<T>(Guid id, string property, object value) where T : class
    {
        var entity = (await Db.Set<T>().FindAsync([id], None))!;
        Db.Entry(entity).Property(property).CurrentValue = value;
        await Db.SaveChangesAsync(None);
    }

    // ---- Bookings ------------------------------------------------------------------------------------

    [Fact]
    public async Task Bookings_are_found_by_number_in_any_spelling_by_booker_or_by_event()
    {
        var w = await AdminWorld.CreateAsync(_host);
        var asha = await w.BookAsync(w.Asha, 2);
        _host.Clock.Advance(TimeSpan.FromMinutes(1));
        var bikash = await w.BookAsync(w.Bikash, 1, other: true);

        (await FindBookingsAsync()).Should().Equal([bikash.BookingNumber, asha.BookingNumber], "newest first");
        (await FindBookingsAsync(asha.BookingNumber.Replace("-", " ").ToLowerInvariant())).Should().Equal(asha.BookingNumber);
        (await FindBookingsAsync("BIKASH@")).Should().Equal(bikash.BookingNumber);
        (await FindBookingsAsync("Asha R")).Should().Equal(asha.BookingNumber);
        (await FindBookingsAsync("pokhara")).Should().Equal(bikash.BookingNumber);
        (await FindBookingsAsync(eventId: w.EventId)).Should().Equal(asha.BookingNumber);
        (await FindBookingsAsync(status: BookingStatus.Confirmed)).Should().BeEmpty();
        (await FindBookingsAsync("%")).Should().BeEmpty("wildcards are searched for literally");
    }

    [Fact]
    public async Task A_bookings_detail_has_its_lines_attendees_history_payments_and_refunds()
    {
        var w = await AdminWorld.CreateAsync(_host);
        var booking = await w.BookAsync(w.Asha, 2);
        var paid = await w.PayAsync(w.Asha, booking);
        await w.Refunds.RequestAsync(new RefundRequester(w.Admin, true), paid.Id, 200m, Reason, None);

        var detail = await Bookings.GetAsync(booking.Id, None);

        detail.Booking.Should().Match<AdminBookingRow>(b => b.Status == BookingStatus.Confirmed && b.Places == 2 && b.TotalAmount == 1000m
            && b.EventTitle == "Kathmandu Design Sprint" && b.BookerName == "Asha Rai" && b.BookerEmail == "asha@example.com");
        detail.Lines.Should().ContainSingle().Which.Should().Match<AdminBookingLine>(l => l.Quantity == 2 && l.UnitPrice == 500m && l.LineTotal == 1000m);
        detail.Attendees.Should().HaveCount(2).And.OnlyContain(a => a.TicketCode != null && a.TicketStatus == IssuedTicketStatus.Valid && a.CheckedInAtUtc == null);
        detail.History.Select(h => h.To).Should().Equal(BookingStatus.PendingPayment, BookingStatus.Confirmed);
        detail.Payments.Should().ContainSingle().Which.Should().Match<AdminPaymentRow>(p =>
            p.Id == paid.Id && p.Status == PaymentStatus.PartiallyRefunded && p.RefundedAmount == 200m);
        detail.Refunds.Should().ContainSingle().Which.Should().Match<AdminRefund>(r =>
            r.Amount == 200m && r.Status == RefundStatus.Succeeded && r.Reason == Reason && r.RequestedBy == BookingActor.Administrator);
        (await FailsAsync(() => Bookings.GetAsync(Guid.NewGuid(), None))).Code.Should().Be(ErrorCodes.NotFound);
    }

    // ---- Payments ------------------------------------------------------------------------------------

    [Fact]
    public async Task Payments_are_found_by_reference_transaction_booking_number_or_payer()
    {
        var w = await AdminWorld.CreateAsync(_host);
        var ashaBooking = await w.BookAsync(w.Asha);
        var asha = await w.PayAsync(w.Asha, ashaBooking);
        _host.Clock.Advance(TimeSpan.FromMinutes(1));
        var bikash = await w.StartAsync(w.Bikash, await w.BookAsync(w.Bikash, other: true));
        var transaction = (await Db.Payments.AsNoTracking().SingleAsync(p => p.Id == asha.Id)).ProviderTransactionId!;

        (await FindPaymentsAsync()).Should().Equal(bikash.Reference, asha.Reference);
        (await FindPaymentsAsync(asha.Reference)).Should().Equal(asha.Reference);
        (await FindPaymentsAsync(transaction)).Should().Equal(asha.Reference);
        (await FindPaymentsAsync(ashaBooking.BookingNumber.ToLowerInvariant())).Should().Equal(asha.Reference);
        (await FindPaymentsAsync("bikash")).Should().Equal(bikash.Reference);
        (await FindPaymentsAsync(status: PaymentStatus.Succeeded)).Should().Equal(asha.Reference);
        (await FindPaymentsAsync(provider: " SIMULATED ")).Should().HaveCount(2);
        (await FindPaymentsAsync(provider: "esewa")).Should().BeEmpty();
    }

    [Fact]
    public async Task A_payments_detail_lists_its_attempts_callbacks_and_refunds()
    {
        var w = await AdminWorld.CreateAsync(_host);
        var paid = await w.PayAsync(w.Asha, await w.BookAsync(w.Asha, 2));
        await w.Refunds.RequestAsync(new RefundRequester(w.Admin, true), paid.Id, null, Reason, None);

        var detail = await Payments.GetAsync(paid.Id, None);

        detail.Payment.Should().Match<AdminPaymentRow>(p => p.Status == PaymentStatus.Refunded && p.Amount == 1000m && p.RefundedAmount == 1000m
            && p.PayerEmail == "asha@example.com" && p.VerifiedAtUtc != null);
        detail.Attempts.Should().ContainSingle().Which.Number.Should().Be(1);
        detail.Refunds.Should().ContainSingle().Which.Amount.Should().Be(1000m);
        (await FailsAsync(() => Payments.GetAsync(Guid.NewGuid(), None))).Code.Should().Be(ErrorCodes.NotFound);
    }

    // ---- The monitor ---------------------------------------------------------------------------------

    [Fact]
    public async Task A_payment_still_open_an_hour_on_is_unsettled_and_one_needing_a_decision_is_listed()
    {
        var w = await AdminWorld.CreateAsync(_host);
        var open = await w.StartAsync(w.Asha, await w.BookAsync(w.Asha));
        var disputed = await w.PayAsync(w.Bikash, await w.BookAsync(w.Bikash));
        await SetAsync<Payment>(disputed.Id, nameof(Payment.Status), PaymentStatus.ReconciliationRequired);

        var early = await Payments.ExceptionsAsync(None);
        _host.Clock.Advance(PaymentExceptions.UnsettledAfter + TimeSpan.FromMinutes(1));
        var later = await Payments.ExceptionsAsync(None);

        early.Unsettled.Should().BeEmpty("the payer may still be on the provider's page");
        early.NeedsDecision.Select(p => p.Id).Should().Equal(disputed.Id);
        later.Unsettled.Select(p => p.Id).Should().Equal(open.Id);
        later.CheckedAtUtc.Should().Be(_host.Clock.GetUtcNow());
        later.FailedRefunds.Should().BeEmpty();
        later.SlowRefunds.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failed_refund_stays_listed_until_a_later_refund_settles_it()
    {
        var w = await AdminWorld.CreateAsync(_host);
        var paid = await w.PayAsync(w.Asha, await w.BookAsync(w.Asha, 2));
        var first = await w.Refunds.RequestAsync(new RefundRequester(w.Admin, true), paid.Id, 300m, Reason, None);
        await SetAsync<Refund>(first.Id, nameof(Refund.Status), RefundStatus.Failed);

        (await Payments.ExceptionsAsync(None)).FailedRefunds.Select(r => r.Id).Should().Equal(first.Id);

        _host.Clock.Advance(TimeSpan.FromMinutes(5));
        await w.Refunds.RequestAsync(new RefundRequester(w.Admin, true), paid.Id, 300m, Reason, None);

        (await Payments.ExceptionsAsync(None)).FailedRefunds.Should().BeEmpty();
    }

    [Fact]
    public async Task A_refund_in_flight_for_more_than_three_days_is_slow()
    {
        var w = await AdminWorld.CreateAsync(_host);
        var paid = await w.PayAsync(w.Asha, await w.BookAsync(w.Asha));
        var refund = await w.Refunds.RequestAsync(new RefundRequester(w.Admin, true), paid.Id, null, Reason, None);
        await SetAsync<Refund>(refund.Id, nameof(Refund.Status), RefundStatus.Processing);

        (await Payments.ExceptionsAsync(None)).SlowRefunds.Should().BeEmpty();
        _host.Clock.Advance(PaymentExceptions.SlowRefundAfter + TimeSpan.FromHours(1));
        (await Payments.ExceptionsAsync(None)).SlowRefunds.Should().ContainSingle().Which.Should().Match<AdminRefund>(r =>
            r.Id == refund.Id && r.PaymentId == paid.Id && r.Status == RefundStatus.Processing);
    }
}
