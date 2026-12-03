import { moneyReceived } from '~features/payments/helpers/payments';
import type { AdminPayment } from '../types';

/** Providers the platform has adapters for; the filter is a plain code match. */
export const knownProviders = [
    { code: 'esewa', name: 'eSewa' },
    { code: 'simulated', name: 'Simulated (test money)' },
] as const;

/** Why this payment cannot be refunded now, or null when it can. */
export const refundBlocker = (p: AdminPayment): string | null => {
    if (p.status === 'RefundPending') return 'A refund is in progress; wait for it to finish.';
    if (p.status === 'ReconciliationRequired') return null; // refunding is one way to settle it
    if (!moneyReceived(p.status)) return 'Nothing was received, so there is nothing to refund.';
    if (p.amount - p.refundedAmount <= 0) return 'Everything has been refunded.';
    return null;
};
