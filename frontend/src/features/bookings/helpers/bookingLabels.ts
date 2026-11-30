import type { ChipProps } from '@mui/material';
import type { BookingStatus } from '../types';

/** How a booking's status reads to its holder. */
export const bookingStatusLabels: Record<BookingStatus, string> = {
    PendingPayment: 'Awaiting payment',
    Confirmed: 'Confirmed',
    Cancelled: 'Cancelled',
    Expired: 'Expired',
    PaymentReview: 'Payment being checked',
};

export const bookingStatusColors: Record<BookingStatus, ChipProps['color']> = {
    PendingPayment: 'warning',
    Confirmed: 'success',
    Cancelled: 'default',
    Expired: 'default',
    PaymentReview: 'info',
};

export const placesLabel = (n: number): string =>
    n === 1 ? '1 place' : `${n.toLocaleString()} places`;
