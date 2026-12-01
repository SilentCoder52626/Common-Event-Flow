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
import { eventDateParts, formatEventTimeRange } from '~features/organizer/helpers/eventTime';
import { ticketKeys, ticketsApi } from '../api/ticketsApi';
import type { MyTicket } from '../types';

const RowLink = createLink(
    React.forwardRef<HTMLAnchorElement, ListItemButtonProps<'a'>>((props, ref) => (
        <ListItemButton component='a' ref={ref} {...props} />
    )),
);

const Row: React.FC<{ item: MyTicket }> = ({ item }) => {
    const { day, rest } = eventDateParts(item.startsAt.utc, item.timeZoneId);
    const { ticket } = item;
    const where = [item.venueName, item.city].filter(Boolean).join(', ');
    return (
        <Box component='li' sx={{ listStyle: 'none', borderBottom: 1, borderColor: 'divider' }}>
            <RowLink
                to='/tickets/$code'
                params={{ code: ticket.code }}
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
                        {item.eventTitle}
                    </Typography>
                    <Typography variant='body2' color='text.secondary'>
                        {formatEventTimeRange(item.startsAt.utc, item.endsAt.utc, item.timeZoneId)}
                        {where ? `, ${where}` : ''}
                    </Typography>
                    <Typography variant='body2'>
                        {ticket.attendeeName}, {ticket.admission}.{' '}
                        <Box component='span' sx={{ fontVariantNumeric: 'tabular-nums' }}>
                            {ticket.code}
                        </Box>
                    </Typography>
                </Stack>
                {ticket.status === 'Void' ? <Chip size='small' label='Cancelled' /> : null}
            </RowLink>
        </Box>
    );
};

const Section: React.FC<{ title: string; items: MyTicket[] }> = ({ title, items }) =>
    items.length === 0 ? null : (
        <Stack component='section' spacing={1} aria-label={title}>
            <Typography variant='h5' component='h2'>
                {title}
            </Typography>
            <Box component='ul' sx={{ p: 0, m: 0, borderTop: 1, borderColor: 'divider' }}>
                {items.map((t) => (
                    <Row key={t.ticket.id} item={t} />
                ))}
            </Box>
        </Stack>
    );

const TicketList: React.FC<{ page: number }> = ({ page }) => {
    const navigate = useNavigate();
    const { data } = useSuspenseQuery({
        queryKey: ticketKeys.mine(page),
        queryFn: () => ticketsApi.listMine(page),
    });

    if (data.totalCount === 0) {
        return (
            <Stack spacing={1.5} alignItems='flex-start' sx={{ py: 4 }}>
                <ConfirmationNumberOutlined
                    sx={{ fontSize: 44, color: 'text.secondary' }}
                    aria-hidden
                />
                <Typography variant='h6' component='p'>
                    No tickets yet
                </Typography>
                <Typography color='text.secondary'>
                    Tickets appear here once a booking is confirmed, one for each person.
                </Typography>
                <Button component={Link} to='/events' variant='contained'>
                    Explore events
                </Button>
            </Stack>
        );
    }
    return (
        <Stack spacing={4}>
            <Section title='Coming up' items={data.items.filter((t) => t.upcoming)} />
            <Section title='Past and cancelled' items={data.items.filter((t) => !t.upcoming)} />
            {data.totalPages > 1 ? (
                <Pagination
                    page={data.page}
                    count={data.totalPages}
                    onChange={(_, next) =>
                        void navigate({
                            to: '/tickets',
                            search: { page: next > 1 ? next : undefined },
                        })
                    }
                    sx={{ alignSelf: 'center' }}
                />
            ) : null}
        </Stack>
    );
};

/** All my tickets (FR-CHK-04): what is coming up first, each opening its QR code. */
export const MyTicketsPage: React.FC<{ page: number }> = ({ page }) => (
    <Stack spacing={3} sx={{ maxWidth: 880 }}>
        <Typography variant='h1'>My tickets</Typography>
        <QueryErrorBoundary fallbackTitle='Could not load your tickets.'>
            <SuspenseLoader minHeight={240} label='Loading tickets'>
                <TicketList page={page} />
            </SuspenseLoader>
        </QueryErrorBoundary>
    </Stack>
);

export default MyTicketsPage;
