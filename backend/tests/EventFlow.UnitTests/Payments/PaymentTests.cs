using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using EventFlow.UnitTests.Bookings;
using FluentAssertions;

namespace EventFlow.UnitTests.Payments;

public class PaymentTests
{
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);

    /// <summary>An unpaid booking of NPR 1,000 (2 × 500).</summary>
    internal static Booking UnpaidBooking() => Booking.Create(BookingTests.Draft(price: 500m, quantity: 2), Now, TimeSpan.FromMinutes(15)).Booking;

    internal static Payment NewPayment() => Payment.Create(UnpaidBooking(), "simulated", Now);

    private static PaymentOutcome Outcome(Payment p, ProviderPaymentStatus status, decimal? amount = 1000m, string? currency = "NPR", string? transaction = "txn-1") =>
        new(status, p.MerchantReference, transaction, amount, currency);

    // ---- Status rules ----------------------------------------------------------------------------

    [Fact]
    public void Only_the_documented_status_changes_are_allowed()
    {
        var allowed = Enum.GetValues<PaymentStatus>()
            .SelectMany(from => Enum.GetValues<PaymentStatus>().Where(to => PaymentStatusRules.CanMove(from, to)).Select(to => $"{from}->{to}"));

        allowed.Should().BeEquivalentTo(
            "Initiated->Pending", "Initiated->Succeeded", "Initiated->Failed", "Initiated->Cancelled", "Initiated->VerificationFailed", "Initiated->ReconciliationRequired",
            "Pending->Succeeded", "Pending->Failed", "Pending->Cancelled", "Pending->VerificationFailed", "Pending->ReconciliationRequired",
            "VerificationFailed->Pending", "VerificationFailed->Succeeded", "VerificationFailed->Failed", "VerificationFailed->Cancelled", "VerificationFailed->ReconciliationRequired",
            "Succeeded->RefundPending", "Succeeded->ReconciliationRequired",
            "RefundPending->Succeeded", "RefundPending->PartiallyRefunded", "RefundPending->Refunded", "RefundPending->ReconciliationRequired",
            "PartiallyRefunded->RefundPending",
            "ReconciliationRequired->Succeeded", "ReconciliationRequired->Failed", "ReconciliationRequired->RefundPending",
            "Failed->ReconciliationRequired", "Cancelled->ReconciliationRequired");
        PaymentStatusRules.IsFinal(PaymentStatus.Refunded).Should().BeTrue();
        Enum.GetValues<PaymentStatus>().Where(PaymentStatusRules.IsOpen).Should().BeEquivalentTo(
            [PaymentStatus.Initiated, PaymentStatus.Pending, PaymentStatus.VerificationFailed]);
    }

    // ---- Creating --------------------------------------------------------------------------------

    [Fact]
    public void A_payment_takes_its_amount_from_the_booking_and_gets_a_random_reference()
    {
        var booking = UnpaidBooking();

        var payment = Payment.Create(booking, " Simulated ", Now);

        payment.Should().Match<Payment>(p =>
            p.BookingId == booking.Id && p.Amount == 1000m && p.CurrencyCode == "NPR" && p.Provider == "simulated"
            && p.Status == PaymentStatus.Initiated && p.InitiatedAtUtc == Now && p.RefundedAmount == 0m);
        payment.MerchantReference.Should().MatchRegex("^EFP-[2-9A-HJKMNP-TV-Z]{12}$").And.HaveLength(Payment.ReferenceLength);
        Enumerable.Range(0, 300).Select(_ => NewPayment().MerchantReference).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Only_an_unpaid_booking_with_something_to_pay_can_be_paid()
    {
        var free = Booking.Create(BookingTests.Draft(price: 0m), Now, TimeSpan.FromMinutes(15)).Booking;
        var expired = UnpaidBooking();
        expired.Expire(Now.AddHours(1));

        var refusals = new[] { free, expired }.Select(b =>
        {
            var act = () => Payment.Create(b, "simulated", Now);
            return act.Should().Throw<DomainException>().Which;
        }).ToList();

        refusals.Should().OnlyContain(e => e.Code == ErrorCodes.PaymentNotAllowed);
        refusals[1].Message.Should().Contain("run out");
    }

    [Fact]
    public void Attempts_are_numbered_and_a_retried_key_finds_its_attempt()
    {
        var payment = NewPayment();

        var first = payment.StartAttempt("attempt-key-1", Now);
        var again = payment.StartAttempt("attempt-key-1", Now.AddSeconds(5));
        var second = payment.StartAttempt("attempt-key-2", Now.AddMinutes(1));

        again.Should().BeSameAs(first);
        payment.Attempts.Select(a => (a.AttemptNumber, a.IdempotencyKey)).Should().Equal((1, "attempt-key-1"), (2, "attempt-key-2"));
        second.Status.Should().Be(PaymentAttemptStatus.Started);

        payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Failed), Now);
        var closed = () => payment.StartAttempt("attempt-key-3", Now);
        closed.Should().Throw<DomainException>().Which.Code.Should().Be(ErrorCodes.PaymentNotAllowed);
    }

    // ---- Applying provider outcomes ------------------------------------------------------------

    [Fact]
    public void A_verified_full_payment_succeeds_and_confirms_the_booking()
    {
        var payment = NewPayment();
        payment.MarkPending("pidx-123");

        var update = payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Succeeded, transaction: "pidx-123"), Now.AddMinutes(2));

        update.Should().Be(new PaymentUpdate(PaymentStatus.Pending, PaymentStatus.Succeeded, BookingAction.Confirm));
        payment.Should().Match<Payment>(p => p.VerifiedAtUtc == Now.AddMinutes(2) && p.ProviderTransactionId == "pidx-123" && p.FailureCode == null);
    }

    [Fact]
    public void The_same_success_again_changes_nothing()
    {
        var payment = NewPayment();
        payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Succeeded), Now);

        var again = payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Succeeded), Now.AddMinutes(1));
        var lateFailure = payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Failed), Now.AddMinutes(2));

        again.Should().Match<PaymentUpdate>(u => u.Duplicate && !u.Changed && u.BookingAction == BookingAction.None);
        lateFailure.Should().Match<PaymentUpdate>(u => u.Duplicate && !u.Changed);
        payment.VerifiedAtUtc.Should().Be(Now);
    }

    [Fact]
    public void A_different_successful_transaction_for_a_paid_payment_needs_a_person_and_changes_nothing()
    {
        var payment = NewPayment();
        payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Succeeded, transaction: "txn-1"), Now);

        var update = payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Succeeded, transaction: "txn-2"), Now);

        update.Should().Match<PaymentUpdate>(u => u.ConflictingTransaction && !u.Duplicate && !u.Changed && u.BookingAction == BookingAction.None);
        payment.ProviderTransactionId.Should().Be("txn-1");
    }

    [Theory]
    [InlineData(999.99, "NPR")]
    [InlineData(1000.01, "NPR")]
    [InlineData(1000.0, "USD")]
    [InlineData(null, "NPR")]
    [InlineData(1000.0, null)]
    public void A_success_that_does_not_match_the_amount_and_currency_goes_to_reconciliation(double? amount, string? currency)
    {
        var payment = NewPayment();

        var update = payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Succeeded, amount is null ? null : (decimal)amount, currency), Now);

        update.Should().Be(new PaymentUpdate(PaymentStatus.Initiated, PaymentStatus.ReconciliationRequired, BookingAction.Review));
        payment.FailureCode.Should().Be("AMOUNT_MISMATCH");
        payment.FailureMessage.Should().EndWith("1000.00 NPR was due.");
        payment.VerifiedAtUtc.Should().BeNull();
    }

    [Fact]
    public void Currency_codes_compare_without_case()
    {
        var payment = NewPayment();

        payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Succeeded, currency: "npr"), Now).To.Should().Be(PaymentStatus.Succeeded);
    }

    [Fact]
    public void Failures_and_cancellations_are_recorded_distinctly_and_repeats_are_ignored()
    {
        var failed = NewPayment();
        var update = failed.ApplyOutcome(Outcome(failed, ProviderPaymentStatus.Failed) with { FailureCode = "INSUFFICIENT_FUNDS", FailureMessage = "Card declined." }, Now);
        update.Should().Be(new PaymentUpdate(PaymentStatus.Initiated, PaymentStatus.Failed, BookingAction.None));
        failed.Should().Match<Payment>(p => p.FailureCode == "INSUFFICIENT_FUNDS" && p.FailureMessage == "Card declined.");
        failed.ApplyOutcome(Outcome(failed, ProviderPaymentStatus.Failed), Now).Duplicate.Should().BeTrue();

        var cancelled = NewPayment();
        cancelled.ApplyOutcome(Outcome(cancelled, ProviderPaymentStatus.Cancelled), Now).To.Should().Be(PaymentStatus.Cancelled);
    }

    [Fact]
    public void Money_reported_after_a_failure_is_never_dropped()
    {
        var payment = NewPayment();
        payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Failed), Now);

        var update = payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Succeeded), Now.AddMinutes(5));

        update.Should().Be(new PaymentUpdate(PaymentStatus.Failed, PaymentStatus.ReconciliationRequired, BookingAction.Review));
        payment.FailureCode.Should().Be("PAID_AFTER_FAILURE");
    }

    [Fact]
    public void An_unclear_answer_is_checked_again_and_can_still_succeed()
    {
        var payment = NewPayment();

        payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Unknown), Now).To.Should().Be(PaymentStatus.VerificationFailed);
        payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Pending), Now).To.Should().Be(PaymentStatus.Pending);
        payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Succeeded), Now).BookingAction.Should().Be(BookingAction.Confirm);
    }

    [Fact]
    public void Under_reconciliation_provider_news_changes_nothing()
    {
        var payment = NewPayment();
        payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Succeeded, amount: 1m), Now);

        payment.ApplyOutcome(Outcome(payment, ProviderPaymentStatus.Succeeded), Now).Should().Match<PaymentUpdate>(u => !u.Changed && u.BookingAction == BookingAction.None);
        payment.Status.Should().Be(PaymentStatus.ReconciliationRequired);
    }

    [Fact]
    public void An_outcome_for_another_payment_is_a_programming_error()
    {
        var payment = NewPayment();

        var act = () => payment.ApplyOutcome(new PaymentOutcome(ProviderPaymentStatus.Succeeded, "EFP-SOMEONEELSE1"), Now);

        act.Should().Throw<InvalidOperationException>();
    }

    // ---- Callback log ----------------------------------------------------------------------------

    [Fact]
    public void Callbacks_keep_a_hash_never_the_payload()
    {
        const string payload = "pidx=abc&mobile=98XXXXXXXX&token=secret-token";

        var log = PaymentCallbackLog.Receive("Khalti", payload, "abc", Now);

        log.PayloadHash.Should().MatchRegex("^[0-9a-f]{64}$").And.Be(PaymentCallbackLog.Hash(payload));
        log.PayloadHash.Should().NotBe(PaymentCallbackLog.Hash(payload + " "));
        typeof(PaymentCallbackLog).GetProperties().Select(p => p.Name).Should().NotContain(["Payload", "Body", "RawPayload"]);
        log.Should().Match<PaymentCallbackLog>(l => l.Provider == "khalti" && l.ProcessingStatus == CallbackProcessingStatus.Received);

        var payment = Guid.NewGuid();
        log.Processed(payment);
        log.Should().Match<PaymentCallbackLog>(l => l.PaymentId == payment && l.ProcessingStatus == CallbackProcessingStatus.Processed);
    }
}
