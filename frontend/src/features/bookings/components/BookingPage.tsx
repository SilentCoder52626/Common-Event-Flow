import ArrowBackRounded from '@mui/icons-material/ArrowBackRounded';
import { Alert, Box, Button, Link as MuiLink, Paper, Stack, Typography } from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import React, { useState } from 'react';
import { ButtonLink } from '~components/ButtonLink/ButtonLink';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { serverClock } from '@/lib/serverClock';
import { formatEventDateTime } from '~features/organizer/helpers/eventTime';
import { bookingKeys, bookingsApi } from '../api/bookingsApi';
import { useCountdown } from '../hooks/useCountdown';
import type { Booking, BookingDetail, Quote } from '../types';
import { BookingSteps } from './BookingSteps';
import { CancelBookingDialog } from './CancelBookingDialog';
import { OrderSummary } from './OrderSummary';
import { TicketStub } from './TicketStub';
import { BookingPaymentSummary } from '~features/payments/components/BookingPaymentSummary';
import { PaymentReturnNotice } from '~features/payments/components/PaymentReturnNotice';
import { PayPanel } from '~features/payments/components/PayPanel';
import { BookingTickets } from '~features/tickets/components/BookingTickets';
import { isOpen, type PaymentReturnSearch } from '~features/payments/helpers/payments';
import { usePaymentReturn } from '~features/payments/hooks/usePaymentReturn';

/** A framed block of the page. */
const Panel: React.FC<{ children: React.ReactNode }> = ({ children }) => (
    <Paper variant='outlined' sx={{ p: { xs: 2.5, sm: 3 } }}>
        {children}
    </Paper>
);

const Section: React.FC<{ title: string; children: React.ReactNode }> = ({ title, children }) => {
    const id = `section-${title.toLowerCase().replaceAll(' ', '-')}`;
    return (
        <Stack component='section' spacing={1.75} aria-labelledby={id}>
            <Typography id={id} variant='h4' component='h2'>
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

interface BookingDetailsProps {
    bookingId: string;
    paymentReturn: PaymentReturnSearch;
    onDismissPaymentReturn: () => void;
}

const BookingDetails: React.FC<BookingDetailsProps> = ({
    bookingId,
    paymentReturn,
    onDismissPaymentReturn,
}) => {
    const [cancelling, setCancelling] = useState(false);
    const returned = usePaymentReturn(paymentReturn.payment, bookingId);
    const { data: detail } = useSuspenseQuery({
        queryKey: bookingKeys.detail(bookingId),
        queryFn: () => bookingsApi.get(bookingId),
        refetchInterval: (query) => {
            const d = query.state.data;
            const b = d?.booking;
            if (b?.status !== 'PendingPayment') return false;
            // Once a hold runs out, look again until the server has expired it.
            if (b.expiresAtUtc && Date.parse(b.expiresAtUtc) <= serverClock.now()) return 5000;
            // A payment is under way (perhaps in another tab): its result shows here by itself.
            return d?.payment && isOpen(d.payment.status) ? 10_000 : false;
        },
    });
    const { booking, event, policy } = detail;
    const zone = event.timeZoneId;
    const holdOver = useCountdown(
        booking.status === 'PendingPayment' ? booking.expiresAtUtc : null,
    ).expired;
    const itemName = (itemId: string): string =>
        booking.items.find((i) => i.id === itemId)?.description ?? '';

    const steps =
        booking.status === 'PendingPayment'
            ? 'pay'
            : booking.status === 'Confirmed'
              ? 'done'
              : null;

    return (
        <Stack spacing={{ xs: 3, md: 4 }}>
            <Stack
                direction='row'
                justifyContent='space-between'
                alignItems='center'
                spacing={2}
                flexWrap='wrap'
                useFlexGap
            >
                <Button
                    component={Link}
                    to='/bookings'
                    size='small'
                    startIcon={<ArrowBackRounded />}
                    sx={{ ml: -1.5, color: 'text.secondary' }}
                >
                    My bookings
                </Button>
                {steps ? <BookingSteps current={steps} paid={booking.paymentRequired} /> : null}
            </Stack>
            <TicketStub detail={detail} />
            {paymentReturn.payment ? (
                <PaymentReturnNotice
                    state={returned}
                    cancelled={paymentReturn.cancelled === true}
                    canPayAgain={booking.status === 'PendingPayment'}
                    onDismiss={onDismissPaymentReturn}
                />
            ) : null}
            <StatusPanel detail={detail} />

            <Box
                sx={{
                    display: 'grid',
                    gap: { xs: 3, md: 5 },
                    gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: 'minmax(0, 1fr) 360px' },
                    alignItems: 'start',
                }}
            >
                <Stack spacing={{ xs: 3, md: 4 }} sx={{ minWidth: 0 }}>
                    {booking.status === 'PendingPayment' && !returned.waiting && !holdOver ? (
                        <Panel>
                            <QueryErrorBoundary fallbackTitle='Could not load the payment methods.'>
                                <SuspenseLoader minHeight={160} label='Loading payment methods'>
                                    <PayPanel
                                        bookingId={booking.id}
                                        amount={booking.totalAmount}
                                        currencyCode={booking.currencyCode}
                                        unfinished={
                                            detail.payment &&
                                            isOpen(detail.payment.status) &&
                                            !paymentReturn.payment
                                                ? {
                                                      provider: detail.payment.provider,
                                                      startedAtLabel: formatEventDateTime(
                                                          detail.payment.createdAtUtc,
                                                          zone,
                                                      ),
                                                  }
                                                : null
                                        }
                                    />
                                </SuspenseLoader>
                            </QueryErrorBoundary>
                        </Panel>
                    ) : null}
                    {booking.status === 'Confirmed' ? (
                        <Section title='Tickets'>
                            <QueryErrorBoundary fallbackTitle='Could not load the tickets.'>
                                <SuspenseLoader minHeight={96} label='Loading tickets'>
                                    <BookingTickets
                                        bookingId={booking.id}
                                        bookingStatus={booking.status}
                                    />
                                </SuspenseLoader>
                            </QueryErrorBoundary>
                        </Section>
                    ) : null}
                    <Section title='Attendees'>
                        <Box
                            component='ol'
                            sx={{ m: 0, p: 0, listStyle: 'none', display: 'grid', gap: 1.5 }}
                        >
                            {booking.attendees.map((a) => (
                                <Box
                                    component='li'
                                    key={a.id}
                                    sx={{
                                        p: 2,
                                        border: 1,
                                        borderColor: 'divider',
                                        borderRadius: 1.5,
                                    }}
                                >
                                    <Typography sx={{ fontWeight: 600 }}>{a.fullName}</Typography>
                                    <Typography variant='body2' color='text.secondary'>
                                        {a.email}
                                        {a.phone ? `, ${a.phone}` : ''}
                                    </Typography>
                                    <Typography variant='body2' color='text.secondary'>
                                        {itemName(a.bookingItemId)}
                                    </Typography>
                                    {a.answers.map((x) => (
                                        <Typography
                                            key={x.questionId}
                                            variant='body2'
                                            sx={{ mt: 0.5 }}
                                        >
                                            {x.question}: {answerText(x.value)}
                                        </Typography>
                                    ))}
                                </Box>
                            ))}
                        </Box>
                    </Section>
                    <Section title='History'>
                        {/* A timeline: each step a dot on one line, newest last, as it happened. */}
                        <Box component='ol' sx={{ m: 0, p: 0, listStyle: 'none' }}>
                            {detail.history.map((h, i) => (
                                <Box
                                    component='li'
                                    key={`${h.to}-${h.atUtc}`}
                                    sx={{
                                        position: 'relative',
                                        pl: 3.5,
                                        pb: i < detail.history.length - 1 ? 2.5 : 0,
                                        '&::before': {
                                            content: '""',
                                            position: 'absolute',
                                            left: 5,
                                            top: 7,
                                            width: 10,
                                            height: 10,
                                            borderRadius: '50%',
                                            bgcolor:
                                                i === detail.history.length - 1
                                                    ? 'text.primary'
                                                    : 'background.paper',
                                            border: 2,
                                            borderColor: 'text.primary',
                                        },
                                        '&::after':
                                            i < detail.history.length - 1
                                                ? {
                                                      content: '""',
                                                      position: 'absolute',
                                                      left: 9,
                                                      top: 20,
                                                      bottom: 0,
                                                      borderLeft: '2px solid',
                                                      borderColor: 'divider',
                                                  }
                                                : undefined,
                                    }}
                                >
                                    <Typography sx={{ fontWeight: 500 }}>
                                        {describeStep(h)}
                                    </Typography>
                                    <Typography variant='body2' color='text.secondary'>
                                        {formatEventDateTime(h.atUtc, zone)}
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
                </Stack>

                <Stack spacing={{ xs: 3, md: 3 }} sx={{ minWidth: 0 }}>
                    <Panel>
                        <Section title='What you booked'>
                            <OrderSummary quote={asQuote(booking)} />
                        </Section>
                    </Panel>
                    {detail.payment &&
                    (detail.payment.status !== 'Pending' || detail.refunds.length > 0) &&
                    booking.status !== 'PendingPayment' ? (
                        <Panel>
                            <Section title='Payment'>
                                <BookingPaymentSummary
                                    payment={detail.payment}
                                    refunds={detail.refunds}
                                    timeZoneId={zone}
                                />
                            </Section>
                        </Panel>
                    ) : null}
                    <Panel>
                        <Section title='Cancellation'>
                            <Typography variant='body2'>{policy.summary}</Typography>
                            {policy.canCancelNow ? (
                                <Stack spacing={1.5} alignItems='flex-start'>
                                    {booking.status === 'Confirmed' && policy.cancelUntilUtc ? (
                                        <Typography variant='body2' color='text.secondary'>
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
                                <Typography variant='body2' color='text.secondary'>
                                    This booking can no longer be cancelled online. Contact the
                                    organizer if your plans change.
                                </Typography>
                            ) : null}
                        </Section>
                    </Panel>
                </Stack>
            </Box>

            <CancelBookingDialog
                detail={detail}
                open={cancelling}
                onClose={() => setCancelling(false)}
            />
        </Stack>
    );
};

/** One booking (FR-BKG-10/11): the ticket, what happens next, the details and what can still be done. */
export const BookingPage: React.FC<{
    bookingId: string;
    /** Set when a payment provider has just sent the payer back here. */
    paymentReturn?: PaymentReturnSearch;
    onDismissPaymentReturn?: () => void;
}> = ({ bookingId, paymentReturn = {}, onDismissPaymentReturn = () => undefined }) => (
    <QueryErrorBoundary fallbackTitle='Could not load this booking.'>
        <SuspenseLoader minHeight={320} label='Loading booking'>
            <BookingDetails
                bookingId={bookingId}
                paymentReturn={paymentReturn}
                onDismissPaymentReturn={onDismissPaymentReturn}
            />
        </SuspenseLoader>
    </QueryErrorBoundary>
);

export default BookingPage;
