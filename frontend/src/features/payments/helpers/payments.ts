import type { PaymentRedirect, PaymentStatus, RefundStatus } from '../types';
import { browser } from './browser';

/** Still waiting for the payer or the provider. */
export const isOpen = (status: PaymentStatus): boolean =>
    status === 'Initiated' || status === 'Pending' || status === 'VerificationFailed';

/** Money was received (even if some has since been refunded). */
export const moneyReceived = (status: PaymentStatus): boolean =>
    status === 'Succeeded' ||
    status === 'RefundPending' ||
    status === 'PartiallyRefunded' ||
    status === 'Refunded';

const providerNames: Record<string, string> = {
    simulated: 'the test payment page',
    esewa: 'eSewa',
};

/** How a provider is named in sentences ("Pay with eSewa", "back from eSewa"). */
export const providerName = (code: string): string => providerNames[code] ?? code;

export const refundStatusLabels: Record<RefundStatus, string> = {
    Pending: 'requested',
    Processing: 'in progress',
    Succeeded: 'refunded',
    Failed: 'failed',
};

/** Sends the payer on to the provider: a plain link, or a form post (eSewa). */
export const goToProvider = (redirect: PaymentRedirect): void => {
    if (redirect.method === 'POST') {
        browser.postForm(redirect.url, redirect.fields);
    } else {
        browser.assign(redirect.url);
    }
};

/** A fresh key per click: each trip to the provider is a new attempt. */
export const newAttemptKey = (): string => `pay-${crypto.randomUUID()}`;

/** The booking page's URL parameters after a provider sends the payer back. */
export interface PaymentReturnSearch {
    payment?: string;
    cancelled?: true;
}

const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export const parsePaymentReturn = (search: Record<string, unknown>): PaymentReturnSearch => {
    const payment =
        typeof search['payment'] === 'string' && uuid.test(search['payment'])
            ? search['payment']
            : undefined;
    const cancelled =
        search['cancelled'] === 1 || search['cancelled'] === '1' || search['cancelled'] === true;
    return {
        ...(payment ? { payment } : {}),
        ...(payment && cancelled ? { cancelled: true as const } : {}),
    };
};

/**
 * What an attendee's own cancellation gives back under the policy: the percentage of what was
 * paid, rounded down to the currency's smallest unit, less refunds already made. Mirrors the
 * server; shown before confirming.
 */
export const policyRefund = (
    paid: number,
    alreadyRefunded: number,
    percent: number,
    currencyCode: string,
): number => {
    if (percent <= 0) return 0;
    const decimals =
        new Intl.NumberFormat('en', { style: 'currency', currency: currencyCode }).resolvedOptions()
            .maximumFractionDigits ?? 2;
    const factor = 10 ** decimals;
    // Work in minor units to avoid float drift (999.99 * 50 / 100).
    const due = Math.floor((Math.round(paid * factor) * percent) / 100) / factor;
    return Math.max(0, Math.round((due - alreadyRefunded) * factor) / factor);
};
