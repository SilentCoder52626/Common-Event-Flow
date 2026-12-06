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
import { EmptyState } from '~components/EmptyState/EmptyState';
import { PageHeader } from '~components/PageHeader/PageHeader';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { eventDateParts } from '~features/organizer/helpers/eventTime';
import { formatMoney } from '~features/organizer/helpers/money';
import { champagne, fonts, ink, ivory } from '@/theme/tokens';
import { bookingKeys, bookingsApi } from '../api/bookingsApi';
import { bookingStatusColors, bookingStatusLabels, placesLabel } from '../helpers/bookingLabels';
import type { BookingSummary } from '../types';

const RowLink = createLink(
    React.forwardRef<HTMLAnchorElement, ListItemButtonProps<'a'>>((props, ref) => (
        <ListItemButton component='a' ref={ref} {...props} />
    )),
);

const Row: React.FC<{ booking: BookingSummary }> = ({ booking: b }) => {
    const { day, rest } = eventDateParts(b.startsAt.utc, b.timeZoneId);
    const amount = b.totalAmount === 0 ? 'Free' : formatMoney(b.totalAmount, b.currencyCode);
    return (
        <Box
            component='li'
            sx={{
                listStyle: 'none',
                border: 1,
                borderColor: 'divider',
                borderRadius: 3.5,
                bgcolor: 'background.paper',
                overflow: 'hidden',
                transition: 'border-color 150ms, box-shadow 150ms',
                '&:hover': { borderColor: 'text.secondary', boxShadow: 3 },
            }}
        >
            <RowLink
                to='/bookings/$bookingId'
                params={{ bookingId: b.id }}
                sx={{
                    p: 0,
                    gap: 0,
                    alignItems: 'stretch',
                    borderRadius: 0,
                    '&:hover': { bgcolor: 'transparent' },
                }}
            >
                {/* The date, printed on a dark stub like the event covers. */}
                <Box
                    aria-hidden
                    sx={{
                        width: { xs: 72, sm: 88 },
                        flexShrink: 0,
                        display: 'flex',
                        flexDirection: 'column',
                        alignItems: 'center',
                        justifyContent: 'center',
                        bgcolor: ink[900],
                        color: ivory[100],
                        borderRight: '1px dashed',
                        borderColor: champagne[500],
                        py: 2,
                    }}
                >
                    <Typography
                        sx={{ fontFamily: fonts.serif, fontSize: '2.25rem', lineHeight: 1 }}
                    >
                        {day}
                    </Typography>
                    <Typography variant='caption' sx={{ color: champagne[300], mt: 0.5 }}>
                        {rest}
                    </Typography>
                </Box>
                <Stack
                    direction={{ xs: 'column', sm: 'row' }}
                    spacing={{ xs: 1, sm: 2 }}
                    alignItems={{ xs: 'flex-start', sm: 'center' }}
                    sx={{ flex: 1, minWidth: 0, p: { xs: 2, sm: 2.5 } }}
                >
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
                        sx={{ flexShrink: 0 }}
                    />
                </Stack>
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
