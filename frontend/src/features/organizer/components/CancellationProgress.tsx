import { Alert, Box, LinearProgress, Stack, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import React from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import {
    cancellationApi,
    organizerEventKeys,
    type CancellationProgress as Progress,
} from '../api/organizerEventsApi';
import { formatMoney } from '../helpers/money';

/** While bookings or refunds are still being worked through, look again this often. */
export const progressPollMs = 5_000;

const busy = (p: Progress): boolean => p.bookingsRemaining > 0 || p.refundsInProgress > 0;

const returned = (p: Progress): string =>
    p.refunded.length === 0
        ? ''
        : p.refunded.map((m) => formatMoney(m.amount, m.currencyCode)).join(' and ');

/**
 * After cancelling (PRD §13.6 step 8): the bookings being cancelled and refunded in the background,
 * and anything a person has to settle.
 */
export const CancellationProgress: React.FC<{ eventId: string }> = ({ eventId }) => {
    const progress = useQuery({
        queryKey: organizerEventKeys.cancellation(eventId),
        queryFn: () => cancellationApi.progress(eventId),
        refetchInterval: (q) => (q.state.data && busy(q.state.data) ? progressPollMs : false),
    });
    const p = progress.data;
    if (progress.error) return <ApiErrorAlert error={progress.error} />;
    if (!p?.eventCancelled) return null;

    const total = p.bookingsRemaining + p.bookingsCancelled;
    const money = returned(p);
    return (
        <Stack
            component='section'
            spacing={1.5}
            aria-labelledby='cancellation-heading'
            sx={{ maxWidth: 720 }}
        >
            <Typography id='cancellation-heading' variant='h6' component='h2'>
                Bookings and refunds
            </Typography>
            {total === 0 ? (
                <Typography>There were no bookings to cancel.</Typography>
            ) : busy(p) ? (
                <Box role='status' aria-live='polite'>
                    <Typography sx={{ mb: 1 }}>
                        {p.bookingsRemaining > 0
                            ? `Cancelling bookings: ${p.bookingsCancelled} of ${total} done.`
                            : `All ${total} bookings are cancelled. Refunds are still being processed.`}
                    </Typography>
                    <LinearProgress
                        variant='determinate'
                        value={total === 0 ? 100 : Math.round((p.bookingsCancelled / total) * 100)}
                        aria-label='Bookings cancelled'
                    />
                </Box>
            ) : (
                <Typography role='status'>
                    {total === 1
                        ? 'The booking is cancelled'
                        : `All ${total} bookings are cancelled`}
                    {money ? ` and ${money} has been refunded.` : '.'}
                </Typography>
            )}
            {p.refundsSucceeded + p.refundsInProgress + p.refundsFailed > 0 ? (
                <Typography color='text.secondary'>
                    Refunds: {p.refundsSucceeded} done{money ? ` (${money})` : ''}
                    {p.refundsInProgress > 0 ? `, ${p.refundsInProgress} in progress` : ''}
                    {p.refundsFailed > 0 ? `, ${p.refundsFailed} failed` : ''}.
                </Typography>
            ) : null}
            {p.needsAttention > 0 ? (
                <Alert severity='warning'>
                    {p.needsAttention === 1
                        ? '1 payment needs'
                        : `${p.needsAttention} payments need`}{' '}
                    a person to settle (a failed refund, or money received that did not match what
                    was due). The platform's administrators will follow up with the people
                    concerned.
                </Alert>
            ) : null}
        </Stack>
    );
};

export default CancellationProgress;
