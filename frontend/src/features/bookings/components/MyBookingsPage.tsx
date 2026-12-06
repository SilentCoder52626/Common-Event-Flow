import ConfirmationNumberOutlined from '@mui/icons-material/ConfirmationNumberOutlined';
import { Box, Button, Chip, Pagination, Stack, Typography } from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { Link, useNavigate } from '@tanstack/react-router';
import { DateStubRow } from '~components/DateStubRow/DateStubRow';
import React from 'react';
import { EmptyState } from '~components/EmptyState/EmptyState';
import { PageHeader } from '~components/PageHeader/PageHeader';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { eventDateParts, formatEventDateTime } from '~features/organizer/helpers/eventTime';
import { formatMoney } from '~features/organizer/helpers/money';
import { bookingKeys, bookingsApi } from '../api/bookingsApi';
import { bookingStatusColors, bookingStatusLabels, placesLabel } from '../helpers/bookingLabels';
import type { BookingSummary } from '../types';

const Row: React.FC<{ booking: BookingSummary }> = ({ booking: b }) => {
    const { day, rest } = eventDateParts(b.startsAt.utc, b.timeZoneId);
    const amount = b.totalAmount === 0 ? 'Free' : formatMoney(b.totalAmount, b.currencyCode);
    return (
        <Box component='li' sx={{ listStyle: 'none' }}>
            <DateStubRow
                to='/bookings/$bookingId'
                params={{ bookingId: b.id }}
                day={day}
                rest={rest}
                dateLabel={formatEventDateTime(b.startsAt.utc, b.timeZoneId)}
                trailing={
                    <Chip
                        size='small'
                        label={bookingStatusLabels[b.status]}
                        color={bookingStatusColors[b.status]}
                    />
                }
            >
                <Typography variant='subtitle1' component='h2' sx={{ fontWeight: 600 }}>
                    {b.eventTitle}
                </Typography>
                <Typography variant='body2' color='text.secondary'>
                    {placesLabel(b.places)}, {amount}. Booking {b.bookingNumber}
                </Typography>
            </DateStubRow>
        </Box>
    );
};

const BookingList: React.FC<{ page: number }> = ({ page }) => {
    const navigate = useNavigate();
    const { data } = useSuspenseQuery({
        queryKey: bookingKeys.list(page),
        queryFn: () => bookingsApi.list(page),
    });

    if (data.totalCount === 0) {
        return (
            <EmptyState
                icon={<ConfirmationNumberOutlined />}
                title='No bookings yet'
                description='When you book an event, it appears here with your booking number.'
                actions={
                    <Button component={Link} to='/events' variant='contained'>
                        Explore events
                    </Button>
                }
            />
        );
    }
    return (
        <Stack spacing={2}>
            <Box
                component='ul'
                aria-label='Your bookings'
                sx={{ p: 0, m: 0, display: 'grid', gap: 1.5 }}
            >
                {data.items.map((b) => (
                    <Row key={b.id} booking={b} />
                ))}
            </Box>
            {data.totalPages > 1 ? (
                <Pagination
                    page={data.page}
                    count={data.totalPages}
                    onChange={(_, next) =>
                        void navigate({
                            to: '/bookings',
                            search: { page: next > 1 ? next : undefined },
                        })
                    }
                    sx={{ alignSelf: 'center' }}
                />
            ) : null}
        </Stack>
    );
};

/** My bookings (FR-BKG-10), newest first. */
export const MyBookingsPage: React.FC<{ page: number }> = ({ page }) => (
    <Stack sx={{ maxWidth: 880 }}>
        <PageHeader
            title='My bookings'
            description='Everything you have booked, newest first. Open one for its tickets, payment and cancellation options.'
        />
        <QueryErrorBoundary fallbackTitle='Could not load your bookings.'>
            <SuspenseLoader label='Loading your bookings'>
                <BookingList page={page} />
            </SuspenseLoader>
        </QueryErrorBoundary>
    </Stack>
);

export default MyBookingsPage;
