import type { BookingStatus } from '~features/bookings/types';
import type { PaymentStatus } from '~features/payments/types';
import type { ReportFilter } from '../types';

export const bookingStatuses: BookingStatus[] = [
    'Confirmed',
    'PendingPayment',
    'PaymentReview',
    'Cancelled',
    'Expired',
];

/** How a payment's status reads to an organizer. */
export const paymentStatusLabels: Record<PaymentStatus, string> = {
    Succeeded: 'Paid',
    PartiallyRefunded: 'Partly refunded',
    Refunded: 'Refunded',
    RefundPending: 'Refund pending',
    Initiated: 'Started, not paid',
    Pending: 'Waiting on the provider',
    VerificationFailed: 'Could not be verified',
    Failed: 'Failed',
    Cancelled: 'Abandoned by the payer',
    ReconciliationRequired: 'Needs reconciliation',
};

export const paymentStatuses = Object.keys(paymentStatusLabels) as PaymentStatus[];

const isoDay = /^\d{4}-\d{2}-\d{2}$/;
export const isIsoDay = (value: unknown): value is string =>
    typeof value === 'string' && isoDay.test(value) && !Number.isNaN(Date.parse(value));

/** Today's date (yyyy-MM-dd) where the event is, since the server counts days in its zone. */
export const todayIn = (timeZone: string, now: Date = new Date()): string => {
    try {
        return new Intl.DateTimeFormat('en-CA', {
            timeZone,
            year: 'numeric',
            month: '2-digit',
            day: '2-digit',
        }).format(now);
    } catch {
        return now.toISOString().slice(0, 10);
    }
};

export const addDays = (day: string, days: number): string => {
    const d = new Date(`${day}T00:00:00Z`);
    d.setUTCDate(d.getUTCDate() + days);
    return d.toISOString().slice(0, 10);
};

export type DateRange = 'any' | 'last7' | 'last30' | 'custom';

/** "Last 7 days" is the last seven days including today: from six days ago, open-ended. */
export const rangeStart = (range: 'last7' | 'last30', today: string): string =>
    addDays(today, range === 'last7' ? -6 : -29);

/** Which choice the dates in a filter amount to. */
export const rangeOf = (filter: ReportFilter, today: string): DateRange => {
    if (!filter.from && !filter.to) return 'any';
    if (!filter.to && filter.from === rangeStart('last7', today)) return 'last7';
    if (!filter.to && filter.from === rangeStart('last30', today)) return 'last30';
    return 'custom';
};

export const isFiltered = (filter: ReportFilter): boolean =>
    Object.values(filter).some((value) => value !== undefined);
