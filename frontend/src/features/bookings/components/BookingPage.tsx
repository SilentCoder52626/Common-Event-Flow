import { Alert, Box, Button, Divider, Link as MuiLink, Stack, Typography } from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { createLink } from '@tanstack/react-router';
import React, { useState } from 'react';
import { ButtonLink } from '~components/ButtonLink/ButtonLink';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { serverClock } from '@/lib/serverClock';
import { formatEventDateTime } from '~features/organizer/helpers/eventTime';
import { bookingKeys, bookingsApi } from '../api/bookingsApi';
import { useCountdown } from '../hooks/useCountdown';
import type { Booking, BookingDetail, Quote } from '../types';
import { CancelBookingDialog } from './CancelBookingDialog';
import { OrderSummary } from './OrderSummary';
import { TicketStub } from './TicketStub';

const RouterLink = createLink(MuiLink);

const Section: React.FC<{ title: string; children: React.ReactNode }> = ({ title, children }) => {
    const id = `section-${title.toLowerCase().replaceAll(' ', '-')}`;
    return (
        <Stack component='section' spacing={1.5} aria-labelledby={id}>
            <Typography id={id} variant='h5' component='h2'>
                {title}
            </Typography>
            {children}
        </Stack>
    );
};

/** The booking's amounts in the order-summary shape. */
const asQuote = (b: Booking): Quote => ({
    currencyCode: b.currencyCode,
    lines: b.items.map((i) => ({ ...i })),
    subtotal: b.subtotal,
    discount: b.discountAmount > 0 ? { amount: b.discountAmount, description: 'Discount' } : null,
    feeAmount: b.feeAmount,
    taxAmount: b.taxAmount,
    totalAmount: b.totalAmount,
    paymentRequired: b.paymentRequired,
});

/** A stored answer as people read it (multiple choices are stored as a JSON list). */
const answerText = (value: string): string => {
    if (value === 'true') return 'Yes';
    if (value === 'false') return 'No';
    if (value.startsWith('[')) {
        try {
            const list = JSON.parse(value) as unknown;
            if (Array.isArray(list)) return list.join(', ');
        } catch {
            return value;
        }
    }
    return value;
};

const stepText: Record<string, string> = {
    'null>PendingPayment': 'Places reserved',
    'null>Confirmed': 'Booked',
    'PendingPayment>Confirmed': 'Payment confirmed',
    'Expired>Confirmed': 'Late payment confirmed',
    'PaymentReview>Confirmed': 'Payment confirmed after review',
    '>Expired': 'Hold ended without payment',
    '>PaymentReview': 'Payment sent for review',
};

const describeStep = (step: BookingDetail['history'][number]): string => {
    if (step.to === 'Cancelled') {
        return step.by === 'Attendee'
            ? 'Cancelled by you'
            : step.by === 'Organizer'
              ? 'Cancelled by the organizer'
              : 'Cancelled';
    }
    return stepText[`${step.from ?? 'null'}>${step.to}`] ?? stepText[`>${step.to}`] ?? step.to;
};

/** What happens next, for the booking's status. */
const StatusPanel: React.FC<{ detail: BookingDetail }> = ({ detail }) => {
    const { booking, event } = detail;
    const countdown = useCountdown(
        booking.status === 'PendingPayment' ? booking.expiresAtUtc : null,
    );
    const zone = event.timeZoneId;
    switch (booking.status) {
        case 'PendingPayment':
            return countdown.expired ? (
                <Alert severity='warning' role='status'>
                    Your hold has ended. Updating the booking…
                </Alert>
            ) : (
                <Alert severity='info' role='status' icon={false}>
                    <Typography sx={{ fontWeight: 600 }}>
                        Pay within{' '}
                        <Box
                            component='span'
                            role='timer'
                            aria-live='off'
                            sx={{ fontVariantNumeric: 'tabular-nums' }}
                        >
                            {countdown.label}
                        </Box>{' '}
                        to keep your places.
                    </Typography>
                    <Typography variant='body2'>
                        They are held until {formatEventDateTime(booking.expiresAtUtc ?? '', zone)}.
                        Online payment is not available yet.
                    </Typography>
                </Alert>
            );
        case 'Confirmed':
            return (
                <Alert severity='success' role='status'>
                    <Typography sx={{ fontWeight: 600 }}>You are booked.</Typography>
                    {event.online ? (
                        <Stack spacing={0.5} sx={{ mt: 1 }}>
                            {event.online.joinUrl ? (
                                <MuiLink
                                    href={event.online.joinUrl}
                                    target='_blank'
                                    rel='noopener noreferrer'
                                    sx={{ fontWeight: 600 }}
                                >
                                    Join online ({event.online.platform})
                                </MuiLink>
                            ) : null}
                            {event.online.joinInstructions ? (
                                <Typography variant='body2'>
                                    {event.online.joinInstructions}
                                </Typography>
                            ) : null}
                        </Stack>
                    ) : null}
                </Alert>
            );
        case 'PaymentReview':
            return (
                <Alert severity='info' role='status'>
                    We are checking your payment. Your booking is updated as soon as that is done.
                </Alert>
            );
        case 'Expired':
            return (
                <Alert
                    severity='warning'
                    role='status'
                    action={
                        <ButtonLink
                            to='/events/$slug'
                            params={{ slug: event.slug }}
                            color='inherit'
                            size='small'
                        >
                            Book again
                        </ButtonLink>
                    }
                >
                    The hold ended before payment, so the places went back on sale.
                </Alert>
            );
        default:
            return (
                <Alert severity='info' role='status'>
                    This booking was cancelled
                    {detail.cancelledAtUtc
                        ? ` on ${formatEventDateTime(detail.cancelledAtUtc, zone)}`
                        : ''}
                    .{detail.cancellationReason ? ` Reason: ${detail.cancellationReason}` : ''}
                </Alert>
            );
    }
};

const BookingDetails: React.FC<{ bookingId: string }> = ({ bookingId }) => {
    const [cancelling, setCancelling] = useState(false);
    const { data: detail } = useSuspenseQuery({
        queryKey: bookingKeys.detail(bookingId),
        queryFn: () => bookingsApi.get(bookingId),
        // Once a hold runs out, look again until the server has expired it.
        refetchInterval: (query) => {
            const b = query.state.data?.booking;
            return b?.status === 'PendingPayment' &&
                b.expiresAtUtc &&
                Date.parse(b.expiresAtUtc) <= serverClock.now()
                ? 5000
                : false;
        },
    });
    const { booking, event, policy } = detail;
    const zone = event.timeZoneId;
    const itemName = (itemId: string): string =>
        booking.items.find((i) => i.id === itemId)?.description ?? '';

    return (
        <Stack spacing={4} sx={{ maxWidth: 880 }}>
            <RouterLink to='/bookings' sx={{ alignSelf: 'flex-start' }}>
                My bookings
            </RouterLink>
            <TicketStub detail={detail} />
            <StatusPanel detail={detail} />

            <Box
                sx={{
                    display: 'grid',
                    gap: 4,
                    gridTemplateColumns: { xs: '1fr', md: '1fr 1fr' },
                    alignItems: 'start',
                }}
            >
                <Section title='What you booked'>
                    <OrderSummary quote={asQuote(booking)} />
                </Section>
                <Section title='Attendees'>
                    <Box component='ol' sx={{ m: 0, pl: 2.5 }}>
                        {booking.attendees.map((a) => (
                            <Box component='li' key={a.id} sx={{ mb: 1.5 }}>
                                <Typography sx={{ fontWeight: 600 }}>{a.fullName}</Typography>
                                <Typography variant='body2' color='text.secondary'>
                                    {a.email}
                                    {a.phone ? `, ${a.phone}` : ''}
                                </Typography>
                                <Typography variant='body2' color='text.secondary'>
                                    {itemName(a.bookingItemId)}
                                </Typography>
                                {a.answers.map((x) => (
                                    <Typography key={x.questionId} variant='body2'>
                                        {x.question}: {answerText(x.value)}
                                    </Typography>
                                ))}
                            </Box>
                        ))}
                    </Box>
                </Section>
            </Box>

            <Divider />
            <Section title='Cancellation'>
                <Typography>{policy.summary}</Typography>
                {policy.canCancelNow ? (
                    <Stack spacing={1.5} alignItems='flex-start'>
                        {booking.status === 'Confirmed' && policy.cancelUntilUtc ? (
                            <Typography color='text.secondary'>
                                You can cancel until{' '}
                                {formatEventDateTime(policy.cancelUntilUtc, zone)}.
                            </Typography>
                        ) : null}
                        <Button
                            variant='outlined'
                            color='error'
                            onClick={() => setCancelling(true)}
                        >
                            Cancel booking
                        </Button>
                    </Stack>
                ) : booking.status === 'Confirmed' ? (
                    <Typography color='text.secondary'>
                        This booking can no longer be cancelled online. Contact the organizer if
                        your plans change.
                    </Typography>
                ) : null}
            </Section>

            <Section title='History'>
                <Box component='ol' sx={{ m: 0, pl: 2.5 }}>
                    {detail.history.map((h) => (
                        <Box component='li' key={`${h.to}-${h.atUtc}`} sx={{ mb: 0.75 }}>
                            <Typography>
                                {describeStep(h)}{' '}
                                <Typography component='span' color='text.secondary'>
                                    {formatEventDateTime(h.atUtc, zone)}
                                </Typography>
                            </Typography>
                            {h.reason ? (
                                <Typography variant='body2' color='text.secondary'>
                                    {h.reason}
                                </Typography>
                            ) : null}
                        </Box>
                    ))}
                </Box>
            </Section>

            <CancelBookingDialog
                detail={detail}
                open={cancelling}
                onClose={() => setCancelling(false)}
            />
        </Stack>
    );
};

/** One booking (FR-BKG-10/11): the ticket, what happens next, the details and what can still be done. */
export const BookingPage: React.FC<{ bookingId: string }> = ({ bookingId }) => (
    <QueryErrorBoundary fallbackTitle='Could not load this booking.'>
        <SuspenseLoader minHeight={320} label='Loading booking'>
            <BookingDetails bookingId={bookingId} />
        </SuspenseLoader>
    </QueryErrorBoundary>
);

export default BookingPage;
