using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;

namespace EventFlow.UnitTests.Bookings;

public class BookingTests
{
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EventStart = new(2027, 3, 20, 12, 15, 0, TimeSpan.Zero);
    private static readonly TimeSpan Hold = TimeSpan.FromMinutes(15);
    private static readonly Guid User = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Ticket = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Slot = Guid.Parse("33333333-3333-3333-3333-333333333333");

    /// <summary>The default event policy: attendees may cancel until 24 h before, no refund, places released.</summary>
    internal static BookingPolicy DefaultPolicy() => BookingPolicy.From(EventPolicy.CreateDefault(Guid.NewGuid()));

    internal static BookingDraft Draft(
        decimal price = 500m,
        int quantity = 2,
        BookingPolicy? policy = null,
        IReadOnlyList<BookingLineDraft>? lines = null,
        IReadOnlyList<AttendeeDraft>? attendees = null) => new(
            User,
            Guid.NewGuid(),
            "NPR",
            "checkout-7f3a9c21",
            EventStart,
            policy ?? DefaultPolicy(),
            lines ?? [new BookingLineDraft(Ticket, null, "  General  ", price, quantity)],
            attendees ?? [new AttendeeDraft(0, " Asha Rai ", "asha@example.com", null, User), new AttendeeDraft(0, "Bikash Thapa", "bikash@example.com", "+977 9800000000")]);

    private static Booking Paid(BookingPolicy? policy = null) => Booking.Create(Draft(policy: policy), Now, Hold).Booking;

    private static Booking Confirmed(BookingPolicy? policy = null)
    {
        var booking = Paid(policy);
        booking.Confirm(Now.AddMinutes(5), BookingActor.System);
        return booking;
    }

    private static DomainException Refused(Action act) => act.Should().Throw<DomainException>().Which;

    // ---- Status rules ----------------------------------------------------------------------------

    [Fact]
    public void Only_the_documented_status_changes_are_allowed()
    {
        var allowed = Enum.GetValues<BookingStatus>()
            .SelectMany(from => Enum.GetValues<BookingStatus>().Where(to => BookingStatusRules.CanMove(from, to)).Select(to => $"{from}->{to}"));

        allowed.Should().BeEquivalentTo(
            "PendingPayment->Confirmed", "PendingPayment->Cancelled", "PendingPayment->Expired", "PendingPayment->PaymentReview",
            "Confirmed->Cancelled",
            "Expired->Confirmed", "Expired->PaymentReview",
            "PaymentReview->Confirmed", "PaymentReview->Cancelled");
        BookingStatusRules.IsFinal(BookingStatus.Cancelled).Should().BeTrue();
        BookingStatusRules.IsFinal(BookingStatus.Expired).Should().BeFalse("a late payment can still revive it");
    }

    [Theory]
    [InlineData(InventoryHold.Reserved, BookingStatus.Confirmed, true, InventoryEffect.ConfirmReserved)]
    [InlineData(InventoryHold.None, BookingStatus.Confirmed, true, InventoryEffect.ReserveAndConfirm)]
    [InlineData(InventoryHold.Reserved, BookingStatus.Expired, true, InventoryEffect.ReleaseReserved)]
    [InlineData(InventoryHold.Reserved, BookingStatus.Cancelled, false, InventoryEffect.ReleaseReserved)]
    [InlineData(InventoryHold.Confirmed, BookingStatus.Cancelled, true, InventoryEffect.ReleaseConfirmed)]
    [InlineData(InventoryHold.Confirmed, BookingStatus.Cancelled, false, InventoryEffect.None)]
    [InlineData(InventoryHold.None, BookingStatus.Cancelled, true, InventoryEffect.None)]
    [InlineData(InventoryHold.Reserved, BookingStatus.PaymentReview, true, InventoryEffect.None)]
    public void The_inventory_effect_follows_what_the_booking_holds(
        InventoryHold held, BookingStatus to, bool releaseConfirmed, InventoryEffect expected) =>
        BookingStatusRules.EffectOf(held, to, releaseConfirmed).Should().Be(expected);

    // ---- Creating --------------------------------------------------------------------------------

    [Fact]
    public void A_paid_booking_holds_its_places_until_the_deadline()
    {
        var (booking, effect) = Booking.Create(Draft(price: 500m, quantity: 2) with { FeeAmount = 20m, TaxAmount = 13m, DiscountAmount = 50m }, Now, Hold);

        effect.Should().Be(InventoryEffect.Reserve);
        booking.Status.Should().Be(BookingStatus.PendingPayment);
        booking.Hold.Should().Be(InventoryHold.Reserved);
        booking.ExpiresAtUtc.Should().Be(Now + Hold);
        booking.ConfirmedAtUtc.Should().BeNull();
        booking.Subtotal.Should().Be(1000m);
        booking.TotalAmount.Should().Be(983m); // 1000 - 50 + 20 + 13
        booking.PaymentRequired.Should().BeTrue();
        booking.Places.Should().Be(2);
        booking.PublicBookingNumber.Should().MatchRegex("^EF-[2-9A-HJKMNP-TV-Z]{4}-[2-9A-HJKMNP-TV-Z]{4}$");
        booking.History.Should().ContainSingle().Which.Should().Match<BookingStatusChange>(h =>
            h.OldStatus == null && h.NewStatus == BookingStatus.PendingPayment && h.ChangedByUserId == User);
    }

    [Fact]
    public void A_free_booking_is_confirmed_at_once_without_payment()
    {
        var (booking, effect) = Booking.Create(Draft(price: 0m), Now, Hold);

        effect.Should().Be(InventoryEffect.ReserveAndConfirm);
        booking.Status.Should().Be(BookingStatus.Confirmed);
        booking.Hold.Should().Be(InventoryHold.Confirmed);
        booking.ConfirmedAtUtc.Should().Be(Now);
        booking.ExpiresAtUtc.Should().BeNull();
        booking.PaymentRequired.Should().BeFalse();
    }

    [Fact]
    public void Lines_and_attendees_are_snapshotted_and_linked()
    {
        var lines = new[]
        {
            new BookingLineDraft(Ticket, Slot, "Conference pass · Workshop A, 20 Mar 18:00", 1500m, 1),
            new BookingLineDraft(null, Slot, "Workshop A only", 300m, 2),
        };
        var attendees = new[]
        {
            new AttendeeDraft(0, "Asha Rai", "asha@example.com"),
            new AttendeeDraft(1, "Bikash Thapa", "bikash@example.com"),
            new AttendeeDraft(1, "Chandra Gurung", "chandra@example.com"),
        };

        var booking = Booking.Create(Draft(lines: lines, attendees: attendees), Now, Hold).Booking;

        booking.Items.Select(i => (i.TicketTypeId, i.EventSlotId, i.LineTotal, i.SortOrder)).Should().Equal(
            (Ticket, Slot, 1500m, 0), (null, Slot, 600m, 1));
        booking.Items.Should().OnlyContain(i => i.CurrencyCode == "NPR" && i.BookingId == booking.Id);
        booking.Attendees.Select(a => a.BookingItemId).Should().Equal(booking.Items[0].Id, booking.Items[1].Id, booking.Items[1].Id);
        booking.TotalAmount.Should().Be(2100m);
    }

    [Fact]
    public void Names_and_descriptions_are_trimmed_and_blank_phones_dropped()
    {
        var booking = Booking.Create(Draft(quantity: 1, attendees: [new AttendeeDraft(0, " Asha Rai ", " asha@example.com ", "  ")]), Now, Hold).Booking;

        booking.Items[0].DescriptionSnapshot.Should().Be("General");
        booking.Attendees[0].Should().Match<Attendee>(a => a.FullName == "Asha Rai" && a.Email == "asha@example.com" && a.Phone == null);
    }

    [Fact]
    public void Every_problem_is_reported_at_once()
    {
        var draft = Draft() with
        {
            CurrencyCode = "XYZ",
            IdempotencyKey = "short",
            FeeAmount = -1m,
            Lines =
            [
                new BookingLineDraft(null, null, "", 10m, 0),
                new BookingLineDraft(Ticket, null, "General", 10m, 1),
                new BookingLineDraft(Ticket, null, "General again", 10m, 1),
            ],
            Attendees =
            [
                new AttendeeDraft(1, "A", "not-an-email", "call me"),
                new AttendeeDraft(1, "Bikash Thapa", "bikash@example.com"),
                new AttendeeDraft(7, "Chandra Gurung", "chandra@example.com"),
            ],
        };

        Refused(() => Booking.Create(draft, Now, Hold)).Errors.Keys.Should().BeEquivalentTo(
            "currencyCode", "idempotencyKey", "feeAmount",
            "lines[0]", "lines[0].quantity", "lines[0].description", "lines[1]", "lines[2]",
            "attendees[0].fullName", "attendees[0].email", "attendees[0].phone", "attendees[2].lineIndex");
    }

    [Fact]
    public void Every_place_needs_exactly_one_attendee()
    {
        Refused(() => Booking.Create(Draft(quantity: 3), Now, Hold)).Errors["lines[0]"].Single().Should().Contain("3 needed, 2 given");
        Refused(() => Booking.Create(Draft(quantity: 1), Now, Hold)).Errors["lines[0]"].Single().Should().Contain("1 needed, 2 given");
    }

    [Fact]
    public void Answers_are_stored_with_their_attendee()
    {
        var question = Guid.NewGuid();
        var attendees = new[]
        {
            new AttendeeDraft(0, "Asha Rai", "asha@example.com", Answers: [new AnswerDraft(question, "T-shirt size", "M")]),
            new AttendeeDraft(0, "Bikash Thapa", "bikash@example.com"),
        };

        var booking = Booking.Create(Draft(attendees: attendees), Now, Hold).Booking;

        booking.Attendees[0].Answers.Should().ContainSingle().Which.Should().Match<AttendeeAnswer>(a =>
            a.QuestionId == question && a.QuestionLabel == "T-shirt size" && a.Value == "M" && a.AttendeeId == booking.Attendees[0].Id);
        booking.Attendees[1].Answers.Should().BeEmpty();
    }

    [Fact]
    public void Prices_must_fit_the_currency_and_a_discount_cannot_exceed_the_total()
    {
        Refused(() => Booking.Create(Draft(price: 10.005m), Now, Hold)).Errors.Should().ContainKey("lines[0].unitPrice");
        Refused(() => Booking.Create(Draft(price: 100m) with { DiscountAmount = 500m }, Now, Hold)).Errors.Should().ContainKey("discountAmount");
    }

    [Fact]
    public void A_booking_needs_lines_attendees_and_a_bounded_size()
    {
        Refused(() => Booking.Create(Draft(lines: [], attendees: []), Now, Hold)).Errors.Keys.Should().Contain(["lines", "attendees"]);
        Refused(() => Booking.Create(Draft(quantity: Booking.MaxPlaces + 1), Now, Hold)).Errors.Should().ContainKey("lines");
    }

    [Fact]
    public void A_paid_hold_must_be_positive_and_at_most_two_hours()
    {
        var act = () => Booking.Create(Draft(), Now, TimeSpan.FromHours(3));
        act.Should().Throw<ArgumentOutOfRangeException>();
        Booking.Create(Draft(price: 0m), Now, TimeSpan.Zero).Booking.Status.Should().Be(BookingStatus.Confirmed, "free bookings hold nothing");
    }

    [Fact]
    public void Booking_numbers_are_random_and_can_be_regenerated()
    {
        var numbers = Enumerable.Range(0, 500).Select(_ => Paid().PublicBookingNumber).ToList();
        numbers.Should().OnlyHaveUniqueItems();

        var booking = Paid();
        var first = booking.PublicBookingNumber;
        booking.RegenerateNumber();
        booking.PublicBookingNumber.Should().NotBe(first).And.HaveLength(Booking.NumberLength);
    }

    // ---- Payment and expiry ----------------------------------------------------------------------

    [Fact]
    public void Verified_payment_confirms_the_held_places()
    {
        var booking = Paid();

        var t = booking.Confirm(Now.AddMinutes(5), BookingActor.System, reason: "Payment verified.");

        t.Should().Be(new BookingTransition(BookingStatus.PendingPayment, BookingStatus.Confirmed, InventoryEffect.ConfirmReserved));
        booking.Hold.Should().Be(InventoryHold.Confirmed);
        booking.ConfirmedAtUtc.Should().Be(Now.AddMinutes(5));
        booking.History[^1].Reason.Should().Be("Payment verified.");
    }

    [Fact]
    public void An_unpaid_booking_expires_only_after_its_deadline_and_only_once()
    {
        var booking = Paid();

        Refused(() => booking.Expire(Now + Hold - TimeSpan.FromSeconds(1))).Code.Should().Be(ErrorCodes.InvalidStatusTransition);
        var t = booking.Expire(Now + Hold);

        t.Effect.Should().Be(InventoryEffect.ReleaseReserved);
        booking.Status.Should().Be(BookingStatus.Expired);
        booking.Hold.Should().Be(InventoryHold.None);
        booking.History[^1].Actor.Should().Be(BookingActor.System);
        // A retried expiry job cannot release the places a second time.
        Refused(() => booking.Expire(Now + Hold)).Code.Should().Be(ErrorCodes.InvalidStatusTransition);
    }

    [Fact]
    public void A_late_payment_takes_the_places_again()
    {
        var booking = Paid();
        booking.Expire(Now + Hold);

        booking.Confirm(Now.AddHours(1), BookingActor.System).Effect.Should().Be(InventoryEffect.ReserveAndConfirm);
        booking.Hold.Should().Be(InventoryHold.Confirmed);
    }

    [Fact]
    public void A_review_keeps_what_the_booking_holds_and_cancelling_it_releases_exactly_that()
    {
        var pending = Paid();
        pending.MarkForPaymentReview(Now.AddMinutes(3), "Amount paid differs from the total.").Effect.Should().Be(InventoryEffect.None);
        pending.Hold.Should().Be(InventoryHold.Reserved);
        pending.Cancel(Now.AddMinutes(10), BookingActor.Administrator, Guid.NewGuid(), "Refunded the mismatched payment.")
            .Effect.Should().Be(InventoryEffect.ReleaseReserved);

        var late = Paid();
        late.Expire(Now + Hold);
        late.MarkForPaymentReview(Now.AddHours(1), "Paid after the places were released.");
        late.Cancel(Now.AddHours(2), BookingActor.System, reason: "Sold out meanwhile; refunded.").Effect.Should().Be(InventoryEffect.None);

        Refused(() => Paid().MarkForPaymentReview(Now, "  ")).Errors.Should().ContainKey("reason");
    }

    // ---- Cancelling ------------------------------------------------------------------------------

    [Fact]
    public void An_attendee_may_cancel_within_the_policy_deadline()
    {
        var booking = Confirmed();

        var t = booking.Cancel(EventStart.AddHours(-24), BookingActor.Attendee, User);

        t.Effect.Should().Be(InventoryEffect.ReleaseConfirmed);
        booking.Should().Match<Booking>(b =>
            b.Status == BookingStatus.Cancelled && b.CancelledBy == BookingActor.Attendee && b.CancelledAtUtc == EventStart.AddHours(-24)
            && b.CancellationReason == null && b.Hold == InventoryHold.None);
    }

    [Fact]
    public void An_attendee_cannot_cancel_after_the_deadline_or_when_the_policy_forbids_it()
    {
        var late = Refused(() => Confirmed().Cancel(EventStart.AddHours(-23), BookingActor.Attendee, User));
        late.Code.Should().Be(ErrorCodes.BookingNotCancellable);
        late.Message.Should().Contain("deadline");

        var strict = DefaultPolicy() with { AttendeeCancellationAllowed = false, CancellationDeadlineHours = null };
        Refused(() => Confirmed(strict).Cancel(Now, BookingActor.Attendee, User)).Message.Should().Contain("does not allow");
    }

    [Fact]
    public void Before_payment_an_attendee_can_always_abandon_the_booking()
    {
        var booking = Paid(DefaultPolicy() with { AttendeeCancellationAllowed = false });

        booking.Cancel(Now.AddMinutes(1), BookingActor.Attendee, User).Effect.Should().Be(InventoryEffect.ReleaseReserved);
    }

    [Fact]
    public void Organizers_need_the_policy_and_a_reason_while_administrators_need_only_a_reason()
    {
        Refused(() => Confirmed().Cancel(Now, BookingActor.Organizer, Guid.NewGuid())).Errors.Should().ContainKey("reason");
        var noOrganizer = DefaultPolicy() with { OrganizerMayCancelBookings = false };
        Refused(() => Confirmed(noOrganizer).Cancel(Now, BookingActor.Organizer, Guid.NewGuid(), "Duplicate booking."))
            .Code.Should().Be(ErrorCodes.BookingNotCancellable);

        var byAdmin = Confirmed(noOrganizer);
        byAdmin.Cancel(Now, BookingActor.Administrator, Guid.NewGuid(), "Fraud investigation.");
        byAdmin.CancellationReason.Should().Be("Fraud investigation.");
    }

    [Fact]
    public void Places_stay_taken_when_the_policy_does_not_release_them()
    {
        var booking = Confirmed(DefaultPolicy() with { ReleaseInventoryOnCancellation = false });

        booking.Cancel(Now, BookingActor.System, reason: "Event cancelled.").Effect.Should().Be(InventoryEffect.None);
        booking.Hold.Should().Be(InventoryHold.Confirmed);
    }

    [Fact]
    public void A_cancelled_booking_never_changes_again()
    {
        var booking = Confirmed();
        booking.Cancel(Now, BookingActor.Attendee, User);

        Refused(() => booking.Confirm(Now, BookingActor.System)).Message.Should().Be("A cancelled booking cannot become confirmed.");
        Refused(() => booking.Cancel(Now, BookingActor.Attendee, User)).Code.Should().Be(ErrorCodes.InvalidStatusTransition);
        booking.History.Select(h => h.NewStatus).Should().Equal(BookingStatus.PendingPayment, BookingStatus.Confirmed, BookingStatus.Cancelled);
    }

    [Fact]
    public void A_reason_is_bounded()
    {
        Refused(() => Confirmed().Cancel(Now, BookingActor.System, reason: new string('x', 501))).Errors.Should().ContainKey("reason");
    }
}
