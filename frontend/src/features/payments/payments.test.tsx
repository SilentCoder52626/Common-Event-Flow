import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { renderWithProviders } from '@/test/renderWithProviders';
import { bookingsApi } from '~features/bookings/api/bookingsApi';
import { bookingDetail } from '~features/bookings/testing/fixtures';
import type { BookingDetail } from '~features/bookings/types';
import { paymentsApi } from './api/paymentsApi';
import { PaymentReturnNotice } from './components/PaymentReturnNotice';
import { browser } from './helpers/browser';
import { goToProvider, parsePaymentReturn, policyRefund } from './helpers/payments';
import type { PaymentReturnState } from './hooks/usePaymentReturn';
import { methods, payment, paymentId, simulatedSession } from './testing/fixtures';

/** A booking of NPR 1,000 waiting for payment, held for another ten minutes. */
const unpaid = (rest: Partial<BookingDetail> = {}): BookingDetail =>
    bookingDetail(
        {
            status: 'PendingPayment',
            paymentRequired: true,
            totalAmount: 1000,
            subtotal: 1000,
            expiresAtUtc: new Date(Date.now() + 10 * 60_000).toISOString(),
            confirmedAtUtc: null,
        },
        { event: { ...bookingDetail().event, online: null }, ...rest },
    );

const confirmed = (rest: Partial<BookingDetail> = {}): BookingDetail =>
    bookingDetail({ paymentRequired: true, totalAmount: 1000, subtotal: 1000 }, rest);

let assign: ReturnType<typeof vi.spyOn>;
let postForm: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
    assign = vi.spyOn(browser, 'assign').mockImplementation(() => undefined);
    postForm = vi.spyOn(browser, 'postForm').mockImplementation(() => undefined);
});

afterEach(() => {
    tokenStore.clear();
});

describe('payment helpers', () => {
    it('reads the return parameters strictly', () => {
        expect(parsePaymentReturn({ payment: paymentId })).toEqual({ payment: paymentId });
        expect(parsePaymentReturn({ payment: paymentId, cancelled: 1 })).toEqual({
            payment: paymentId,
            cancelled: true,
        });
        expect(parsePaymentReturn({ payment: 'not-an-id', cancelled: '1' })).toEqual({});
        expect(parsePaymentReturn({ cancelled: 1 })).toEqual({});
    });

    it('works out the policy refund as the server does', () => {
        expect(policyRefund(999.99, 0, 50, 'NPR')).toBe(499.99);
        expect(policyRefund(1000, 300, 50, 'NPR')).toBe(200);
        expect(policyRefund(1000, 600, 50, 'NPR')).toBe(0);
        expect(policyRefund(1000, 0, 0, 'NPR')).toBe(0);
        expect(policyRefund(1499, 0, 50, 'JPY')).toBe(749);
    });

    it('opens a link or posts a form, as the provider asks', () => {
        goToProvider({ url: 'https://pay.example/session/1', method: 'GET', fields: {} });
        goToProvider({
            url: 'https://rc-epay.esewa.com.np/api/epay/main/v2/form',
            method: 'POST',
            fields: { total_amount: '1000', signature: 'abc=' },
        });

        expect(assign).toHaveBeenCalledWith('https://pay.example/session/1');
        expect(postForm).toHaveBeenCalledWith(
            'https://rc-epay.esewa.com.np/api/epay/main/v2/form',
            {
                total_amount: '1000',
                signature: 'abc=',
            },
        );
    });

    it('builds a hidden form with every field and submits it', () => {
        postForm.mockRestore();
        const submit = vi
            .spyOn(HTMLFormElement.prototype, 'submit')
            .mockImplementation(() => undefined);

        browser.postForm('https://rc-epay.esewa.com.np/api/epay/main/v2/form', {
            amount: '1000',
            signature: 'a+b/c=',
        });

        const form = document.body.querySelector('form[method="post"]') as HTMLFormElement;
        expect(form.action).toBe('https://rc-epay.esewa.com.np/api/epay/main/v2/form');
        expect(Object.fromEntries(new FormData(form))).toEqual({
            amount: '1000',
            signature: 'a+b/c=',
        });
        expect(submit).toHaveBeenCalledOnce();
        form.remove();
    });
});

describe('paying for a booking', () => {
    it('starts a payment with the chosen method and posts eSewa’s form', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(unpaid());
        vi.spyOn(paymentsApi, 'methods').mockResolvedValue(methods());
        const redirect = {
            url: 'https://rc-epay.esewa.com.np/api/epay/main/v2/form',
            method: 'POST' as const,
            fields: { transaction_uuid: 'EFP-7K3M9QX2ABCD', signature: 'abc=' },
        };
        const start = vi.spyOn(paymentsApi, 'start').mockResolvedValue(payment({ redirect }));
        await renderApp('/bookings/booking-1', { signedIn: true });

        const methodGroup = await screen.findByRole('radiogroup', { name: 'Payment method' });
        expect(within(methodGroup).getByRole('radio', { name: 'eSewa' })).toBeChecked();
        expect(within(methodGroup).getByText('No real money')).toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: /^Pay NPR\s1,000\.00$/ }));

        expect(start).toHaveBeenCalledWith('booking-1', 'esewa', expect.stringMatching(/^pay-/));
        await waitFor(() => expect(postForm).toHaveBeenCalledWith(redirect.url, redirect.fields));
        expect(screen.getByRole('button', { name: 'Opening eSewa…' })).toBeDisabled();
    });

    it('uses a new attempt key for every click', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(unpaid());
        vi.spyOn(paymentsApi, 'methods').mockResolvedValue(methods());
        const start = vi
            .spyOn(paymentsApi, 'start')
            .mockRejectedValueOnce(
                new ApiError({
                    status: 422,
                    code: 'PAYMENT_PROVIDER_UNAVAILABLE',
                    message: 'eSewa could not start the payment. Try again in a moment.',
                }),
            )
            .mockResolvedValueOnce(
                payment({
                    provider: 'simulated',
                    redirect: {
                        url: 'http://localhost:3000/pay/simulated/EFP-1',
                        method: 'GET',
                        fields: {},
                    },
                }),
            );
        await renderApp('/bookings/booking-1', { signedIn: true });

        await userEvent.click(await screen.findByRole('button', { name: /^Pay NPR\s1,000\.00$/ }));
        expect(await screen.findByText(/could not start the payment/)).toBeInTheDocument();
        await userEvent.click(screen.getByRole('radio', { name: /Simulated payment/ }));
        expect(screen.getByText(/You choose the outcome on a test page/)).toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: /^Pay NPR\s1,000\.00$/ }));

        await waitFor(() =>
            expect(assign).toHaveBeenCalledWith('http://localhost:3000/pay/simulated/EFP-1'),
        );
        const [first, second] = start.mock.calls;
        expect(first?.[1]).toBe('esewa');
        expect(second?.[1]).toBe('simulated');
        expect(first?.[2]).not.toBe(second?.[2]);
    });

    it('says so when no payment method is available', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(unpaid());
        vi.spyOn(paymentsApi, 'methods').mockResolvedValue([]);
        await renderApp('/bookings/booking-1', { signedIn: true });

        expect(
            await screen.findByText(/Online payment is not available right now/),
        ).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: /^Pay / })).not.toBeInTheDocument();
    });

    it('mentions a payment started earlier that has not finished', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(
            unpaid({
                payment: {
                    id: paymentId,
                    provider: 'esewa',
                    status: 'Pending',
                    amount: 1000,
                    refundedAmount: 0,
                    currencyCode: 'NPR',
                    failureMessage: null,
                    createdAtUtc: '2027-03-01T04:00:00Z',
                },
            }),
        );
        vi.spyOn(paymentsApi, 'methods').mockResolvedValue(methods());
        await renderApp('/bookings/booking-1', { signedIn: true });

        expect(await screen.findByText(/You started paying with eSewa at/)).toBeInTheDocument();
    });
});

describe('coming back from the provider', () => {
    it('verifies with the server, shows the result and refreshes the booking', async () => {
        const get = vi
            .spyOn(bookingsApi, 'get')
            .mockResolvedValueOnce(unpaid())
            .mockResolvedValue(confirmed());
        vi.spyOn(paymentsApi, 'methods').mockResolvedValue(methods());
        const verify = vi
            .spyOn(paymentsApi, 'verify')
            .mockResolvedValue(payment({ status: 'Succeeded', bookingStatus: 'Confirmed' }));
        await renderApp(`/bookings/booking-1?payment=${paymentId}`, { signedIn: true });

        expect(await screen.findByText('Payment of NPR 1,000.00 received.')).toBeInTheDocument();
        expect(await screen.findByText('You are booked.')).toBeInTheDocument();
        expect(verify).toHaveBeenCalledOnce();
        expect(get.mock.calls.length).toBeGreaterThanOrEqual(2);
        expect(screen.queryByRole('button', { name: /^Pay / })).not.toBeInTheDocument();
    });

    it('waits while the provider has not decided, without offering to pay again', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValueOnce(unpaid()).mockResolvedValue(confirmed());
        vi.spyOn(paymentsApi, 'methods').mockResolvedValue(methods());
        vi.spyOn(paymentsApi, 'verify').mockResolvedValue(payment({ status: 'Pending' }));
        const poll = vi
            .spyOn(paymentsApi, 'get')
            .mockResolvedValue(payment({ status: 'Succeeded', bookingStatus: 'Confirmed' }));
        await renderApp(`/bookings/booking-1?payment=${paymentId}`, { signedIn: true });

        expect(await screen.findByText(/Checking your payment with eSewa/)).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: /^Pay / })).not.toBeInTheDocument();

        expect(
            await screen.findByText('Payment of NPR 1,000.00 received.', {}, { timeout: 6000 }),
        ).toBeInTheDocument();
        expect(poll).toHaveBeenCalled();
    }, 10_000);

    it('explains a failed payment and offers to try again', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(unpaid());
        vi.spyOn(paymentsApi, 'methods').mockResolvedValue(methods());
        vi.spyOn(paymentsApi, 'verify').mockResolvedValue(
            payment({ status: 'Failed', failureMessage: 'The simulated payment was declined.' }),
        );
        await renderApp(`/bookings/booking-1?payment=${paymentId}`, { signedIn: true });

        const alert = await screen.findByText('The payment did not go through.');
        expect(alert.parentElement).toHaveTextContent('The simulated payment was declined.');
        expect(alert.parentElement).toHaveTextContent('you can try again below');
        expect(await screen.findByRole('button', { name: /^Pay NPR\s1,000\.00$/ })).toBeEnabled();
    });

    it('handles the payer leaving the provider without paying, and can be dismissed', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(unpaid());
        vi.spyOn(paymentsApi, 'methods').mockResolvedValue(methods());
        vi.spyOn(paymentsApi, 'verify').mockResolvedValue(payment({ status: 'Cancelled' }));
        const { router } = await renderApp(`/bookings/booking-1?payment=${paymentId}&cancelled=1`, {
            signedIn: true,
        });

        expect(await screen.findByText(/The payment was not completed/)).toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: 'Dismiss' }));

        await waitFor(() => expect(router.state.location.search).toEqual({}));
        expect(screen.queryByText(/The payment was not completed/)).not.toBeInTheDocument();
    });

    it('asks the payer not to pay twice when the provider is slow, and checks again on request', async () => {
        const checkAgain = vi.fn();
        const state: PaymentReturnState = {
            payment: payment({ status: 'Pending' }),
            waiting: false,
            stalled: true,
            error: null,
            checkAgain,
            checking: false,
        };
        renderWithProviders(
            <PaymentReturnNotice
                state={state}
                cancelled={false}
                canPayAgain
                onDismiss={() => undefined}
            />,
        );

        expect(screen.getByText('No confirmation from eSewa yet.')).toBeInTheDocument();
        expect(screen.getByText(/Please do not pay twice/)).toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: 'Check again' }));
        expect(checkAgain).toHaveBeenCalledOnce();
    });
});

describe('the test payment page', () => {
    const reference = 'EFP-7K3M9QX2ABCD';

    it('pays and sends the payer back', async () => {
        vi.spyOn(paymentsApi, 'simulatedSession').mockResolvedValue(simulatedSession());
        const complete = vi
            .spyOn(paymentsApi, 'completeSimulated')
            .mockResolvedValue({ returnUrl: simulatedSession().returnUrl });
        await renderApp(`/pay/simulated/${reference}`, { signedIn: true });

        expect(await screen.findByRole('heading', { name: 'Test payment' })).toBeInTheDocument();
        expect(screen.getByText(/No real money moves/)).toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: /^Pay NPR\s1,000\.00$/ }));

        expect(complete).toHaveBeenCalledWith(reference, { choice: 'Pay', sendCallback: true });
        await waitFor(() => expect(assign).toHaveBeenCalledWith(simulatedSession().returnUrl));
    });

    it('can report a different amount, stay quiet, or decline', async () => {
        vi.spyOn(paymentsApi, 'simulatedSession').mockResolvedValue(simulatedSession());
        const complete = vi
            .spyOn(paymentsApi, 'completeSimulated')
            .mockResolvedValue({ returnUrl: simulatedSession().returnUrl });
        await renderApp(`/pay/simulated/${reference}`, { signedIn: true });

        await userEvent.click(await screen.findByRole('button', { name: 'Test options' }));
        await userEvent.type(
            screen.getByRole('spinbutton', { name: 'Amount the provider reports' }),
            '10',
        );
        await userEvent.click(
            screen.getByRole('checkbox', { name: /Notify the platform right away/ }),
        );
        await userEvent.click(screen.getByRole('button', { name: /^Pay NPR\s1,000\.00$/ }));

        expect(complete).toHaveBeenLastCalledWith(reference, {
            choice: 'Pay',
            paidAmount: 10,
            sendCallback: false,
        });
    });

    it('declines', async () => {
        vi.spyOn(paymentsApi, 'simulatedSession').mockResolvedValue(simulatedSession());
        const complete = vi
            .spyOn(paymentsApi, 'completeSimulated')
            .mockResolvedValue({ returnUrl: simulatedSession().returnUrl });
        await renderApp(`/pay/simulated/${reference}`, { signedIn: true });

        await userEvent.click(await screen.findByRole('button', { name: 'Decline payment' }));

        expect(complete).toHaveBeenCalledWith(reference, { choice: 'Fail', sendCallback: true });
    });

    it('only links back once the payment is finished', async () => {
        vi.spyOn(paymentsApi, 'simulatedSession').mockResolvedValue(
            simulatedSession({ status: 'Paid' }),
        );
        await renderApp(`/pay/simulated/${reference}`, { signedIn: true });

        expect(await screen.findByText('This test payment was already paid.')).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: /^Pay / })).not.toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: 'Back to booking' }));
        expect(assign).toHaveBeenCalledWith(simulatedSession().returnUrl);
    });
});

describe('paid bookings', () => {
    const paidPayment = {
        id: paymentId,
        provider: 'esewa',
        status: 'PartiallyRefunded' as const,
        amount: 1000,
        refundedAmount: 500,
        currencyCode: 'NPR',
        failureMessage: null,
        createdAtUtc: '2027-03-01T04:00:00Z',
    };

    it('show what was paid and refunded', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(
            confirmed({
                payment: paidPayment,
                refunds: [
                    {
                        id: 'r-1',
                        amount: 500,
                        currencyCode: 'NPR',
                        status: 'Succeeded',
                        requestedAtUtc: '2027-03-02T04:00:00Z',
                        completedAtUtc: '2027-03-02T04:00:05Z',
                    },
                ],
            }),
        );
        await renderApp('/bookings/booking-1', { signedIn: true });

        const section = await screen.findByRole('region', { name: 'Payment' });
        expect(section).toHaveTextContent('Paid NPR 1,000.00 with eSewa.');
        expect(within(section).getByRole('list', { name: 'Refunds' })).toHaveTextContent(
            'Refund of NPR 500.00: refunded',
        );
    });

    it('show the refund before the attendee confirms cancelling', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(
            confirmed({
                payment: { ...paidPayment, status: 'Succeeded', amount: 999.99, refundedAmount: 0 },
                policy: {
                    ...bookingDetail().policy,
                    refundPercent: 50,
                    summary:
                        'Cancellation allowed until 24 hours before the event starts, with a 50% refund.',
                },
            }),
        );
        await renderApp('/bookings/booking-1', { signedIn: true });

        await userEvent.click(await screen.findByRole('button', { name: 'Cancel booking' }));
        const dialog = await screen.findByRole('dialog');

        expect(dialog).toHaveTextContent('You get NPR 499.99 back, to the account you paid with.');
    });
});
