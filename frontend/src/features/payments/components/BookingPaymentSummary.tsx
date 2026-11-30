import { Box, Stack, Typography } from '@mui/material';
import React from 'react';
import type { BookingPayment, BookingRefund } from '~features/bookings/types';
import { formatEventDateTime } from '~features/organizer/helpers/eventTime';
import { formatMoney } from '~features/organizer/helpers/money';
import { moneyReceived, providerName, refundStatusLabels } from '../helpers/payments';

interface BookingPaymentSummaryProps {
    payment: BookingPayment;
    refunds: BookingRefund[];
    timeZoneId: string;
}

/** What was paid for a booking and what has been, or is being, given back. */
export const BookingPaymentSummary: React.FC<BookingPaymentSummaryProps> = ({
    payment,
    refunds,
    timeZoneId,
}) => (
    <Stack spacing={1}>
        <Typography>
            {moneyReceived(payment.status)
                ? `Paid ${formatMoney(payment.amount, payment.currencyCode)} with ${providerName(payment.provider)}.`
                : payment.status === 'ReconciliationRequired'
                  ? `Your payment with ${providerName(payment.provider)} is being checked.`
                  : `No payment received yet.`}
        </Typography>
        {refunds.length > 0 ? (
            <Box component='ul' sx={{ m: 0, pl: 2.5 }} aria-label='Refunds'>
                {refunds.map((r) => (
                    <Box component='li' key={r.id} sx={{ mb: 0.5 }}>
                        <Typography>
                            Refund of {formatMoney(r.amount, r.currencyCode)}:{' '}
                            {refundStatusLabels[r.status]}
                            <Typography component='span' color='text.secondary'>
                                {' '}
                                {formatEventDateTime(
                                    r.completedAtUtc ?? r.requestedAtUtc,
                                    timeZoneId,
                                )}
                            </Typography>
                        </Typography>
                    </Box>
                ))}
            </Box>
        ) : null}
        {refunds.some((r) => r.status === 'Pending' || r.status === 'Processing') ? (
            <Typography variant='body2' color='text.secondary'>
                Refunds go back to the account you paid with; the provider may take a few days.
            </Typography>
        ) : null}
    </Stack>
);

export default BookingPaymentSummary;
