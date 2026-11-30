using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using FluentAssertions;

namespace EventFlow.UnitTests.Payments;

public class RefundTests
{
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private static Payment Paid()
    {
        var payment = PaymentTests.NewPayment(); // NPR 1,000
        payment.ApplyOutcome(new PaymentOutcome(ProviderPaymentStatus.Succeeded, payment.MerchantReference, "txn-1", 1000m, "NPR"), Now);
        return payment;
    }

    private static DomainException Refused(Action act) => act.Should().Throw<DomainException>().Which;

    [Fact]
    public void Refund_statuses_only_move_forward()
    {
        var allowed = Enum.GetValues<RefundStatus>()
            .SelectMany(from => Enum.GetValues<RefundStatus>().Where(to => RefundStatusRules.CanMove(from, to)).Select(to => $"{from}->{to}"));

        allowed.Should().BeEquivalentTo("Pending->Processing", "Pending->Succeeded", "Pending->Failed", "Processing->Succeeded", "Processing->Failed");
    }

    [Fact]
    public void A_full_refund_records_the_money_back_and_ends_the_payment()
    {
        var payment = Paid();

        var refund = payment.RequestRefund(1000m, "Late payment.", BookingActor.System, Now);
        payment.Status.Should().Be(PaymentStatus.RefundPending);
        refund.Should().Match<Refund>(r => r.PaymentId == payment.Id && r.BookingId == payment.BookingId && r.Amount == 1000m
            && r.CurrencyCode == "NPR" && r.Status == RefundStatus.Pending && r.RequestedBy == BookingActor.System);

        payment.CompleteRefund(refund, succeeded: true, "SIMR-1", null, Now.AddMinutes(1));

        payment.Should().Match<Payment>(p => p.Status == PaymentStatus.Refunded && p.RefundedAmount == 1000m && p.Refundable == 0m);
        refund.Should().Match<Refund>(r => r.Status == RefundStatus.Succeeded && r.ProviderRefundReference == "SIMR-1" && r.CompletedAtUtc == Now.AddMinutes(1));
    }

    [Fact]
    public void Partial_refunds_add_up_and_never_exceed_what_was_paid()
    {
        var payment = Paid();

        var first = payment.RequestRefund(300m, "Goodwill.", BookingActor.Organizer, Now);
        payment.CompleteRefund(first, true, null, null, Now);
        payment.Should().Match<Payment>(p => p.Status == PaymentStatus.PartiallyRefunded && p.RefundedAmount == 300m && p.Refundable == 700m);

        Refused(() => payment.RequestRefund(700.01m, "Too much.", BookingActor.Organizer, Now)).Errors.Should().ContainKey("amount");
        Refused(() => payment.RequestRefund(0m, "Nothing.", BookingActor.Organizer, Now)).Errors.Should().ContainKey("amount");
        Refused(() => payment.RequestRefund(10.001m, "Not a valid amount.", BookingActor.Organizer, Now)).Errors.Should().ContainKey("amount");

        var rest = payment.RequestRefund(700m, "The rest.", BookingActor.Organizer, Now);
        payment.CompleteRefund(rest, true, null, null, Now);
        payment.Status.Should().Be(PaymentStatus.Refunded);
    }

    [Fact]
    public void Only_one_refund_at_a_time_and_only_for_money_received()
    {
        var payment = Paid();
        payment.RequestRefund(100m, "First.", BookingActor.Organizer, Now);

        Refused(() => payment.RequestRefund(100m, "Second.", BookingActor.Organizer, Now)).Message.Should().Contain("already in progress");
        Refused(() => PaymentTests.NewPayment().RequestRefund(100m, "Unpaid.", BookingActor.Organizer, Now)).Code.Should().Be(ErrorCodes.RefundNotAllowed);
    }

    [Fact]
    public void A_failed_refund_puts_the_payment_back_as_it_was()
    {
        var paid = Paid();
        var refund = paid.RequestRefund(1000m, "Late.", BookingActor.System, Now);
        paid.CompleteRefund(refund, succeeded: false, null, "Card account closed.", Now);
        paid.Should().Match<Payment>(p => p.Status == PaymentStatus.Succeeded && p.RefundedAmount == 0m);
        refund.Should().Match<Refund>(r => r.Status == RefundStatus.Failed && r.FailureMessage == "Card account closed.");

        var disputed = PaymentTests.NewPayment();
        disputed.ApplyOutcome(new PaymentOutcome(ProviderPaymentStatus.Succeeded, disputed.MerchantReference, "txn-1", 10m, "NPR"), Now);
        var back = disputed.RequestRefund(disputed.Amount, "Wrong amount paid.", BookingActor.Administrator, Now);
        disputed.CompleteRefund(back, false, null, "Declined.", Now);
        disputed.Status.Should().Be(PaymentStatus.ReconciliationRequired);
    }

    [Fact]
    public void Repeated_success_news_after_a_refund_changes_nothing()
    {
        var payment = Paid();
        var refund = payment.RequestRefund(1000m, "Late.", BookingActor.System, Now);
        payment.CompleteRefund(refund, true, null, null, Now);

        payment.ApplyOutcome(new PaymentOutcome(ProviderPaymentStatus.Succeeded, payment.MerchantReference, "txn-1", 1000m, "NPR"), Now)
            .Should().Match<PaymentUpdate>(u => u.Duplicate && !u.Changed && u.BookingAction == BookingAction.None);
    }
}
