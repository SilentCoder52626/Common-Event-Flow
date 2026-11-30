import ConfirmationNumberOutlined from '@mui/icons-material/ConfirmationNumberOutlined';
import {
    Box,
    Button,
    Chip,
    ListItemButton,
    type ListItemButtonProps,
    Pagination,
    Stack,
    Typography,
} from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { createLink, Link, useNavigate } from '@tanstack/react-router';
import React from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { formatMoney } from '~features/organizer/helpers/money';
import { bookingKeys, bookingsApi } from '../api/bookingsApi';
import { bookingStatusColors, bookingStatusLabels, placesLabel } from '../helpers/bookingLabels';
import type { BookingSummary } from '../types';

const RowLink = createLink(
    React.forwardRef<HTMLAnchorElement, ListItemButtonProps<'a'>>((props, ref) => (
        <ListItemButton component='a' ref={ref} {...props} />
    )),
);

/** "20" and "Mar 2027" in the event's own zone: the date block that leads each row. */
const dateParts = (utc: string, zone: string): { day: string; rest: string } => {
    const at = new Date(utc);
    const part = (options: Intl.DateTimeFormatOptions): string => {
        try {
            return new Intl.DateTimeFormat(undefined, { ...options, timeZone: zone }).format(at);
        } catch {
            return new Intl.DateTimeFormat(undefined, options).format(at);
        }
    };
    return { day: part({ day: 'numeric' }), rest: part({ month: 'short', year: 'numeric' }) };
};

const Row: React.FC<{ booking: BookingSummary }> = ({ booking: b }) => {
    const { day, rest } = dateParts(b.startsAt.utc, b.timeZoneId);
    const amount = b.totalAmount === 0 ? 'Free' : formatMoney(b.totalAmount, b.currencyCode);
    return (
        <Box component='li' sx={{ listStyle: 'none', borderBottom: 1, borderColor: 'divider' }}>
            <RowLink
                to='/bookings/$bookingId'
                params={{ bookingId: b.id }}
                sx={{
                    py: 2,
                    px: { xs: 1, sm: 2 },
                    gap: { xs: 2, sm: 3 },
                    alignItems: 'flex-start',
                }}
            >
                <Box sx={{ width: 64, flexShrink: 0, textAlign: 'center' }} aria-hidden>
                    <Typography sx={{ fontSize: '1.75rem', fontWeight: 700, lineHeight: 1 }}>
                        {day}
                    </Typography>
                    <Typography variant='body2' color='text.secondary'>
                        {rest}
                    </Typography>
                </Box>
                <Stack spacing={0.5} sx={{ minWidth: 0, flex: 1 }}>
                    <Typography variant='subtitle1' component='h2' sx={{ fontWeight: 600 }}>
                        {b.eventTitle}
                    </Typography>
                    <Typography variant='body2' color='text.secondary'>
                        {placesLabel(b.places)}, {amount}. Booking {b.bookingNumber}
                    </Typography>
                </Stack>
                <Chip
                    size='small'
                    label={bookingStatusLabels[b.status]}
                    color={bookingStatusColors[b.status]}
                />
            </RowLink>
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
            <Stack spacing={1.5} alignItems='flex-start' sx={{ py: 4 }}>
                <ConfirmationNumberOutlined
                    sx={{ fontSize: 44, color: 'text.secondary' }}
                    aria-hidden
                />
                <Typography variant='h6' component='p'>
                    No bookings yet
                </Typography>
                <Typography color='text.secondary'>
                    When you book an event, it appears here with your booking number.
                </Typography>
                <Button component={Link} to='/events' variant='contained'>
                    Explore events
                </Button>
            </Stack>
        );
    }
    return (
        <Stack spacing={2}>
            <Box
                component='ul'
                aria-label='Your bookings'
                sx={{ p: 0, m: 0, borderTop: 1, borderColor: 'divider' }}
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
    <Stack spacing={3} sx={{ maxWidth: 880 }}>
        <Typography variant='h1'>My bookings</Typography>
        <QueryErrorBoundary fallbackTitle='Could not load your bookings.'>
            <SuspenseLoader label='Loading your bookings'>
                <BookingList page={page} />
            </SuspenseLoader>
        </QueryErrorBoundary>
    </Stack>
);

export default MyBookingsPage;
