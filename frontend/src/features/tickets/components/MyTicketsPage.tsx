import ConfirmationNumberOutlined from '@mui/icons-material/ConfirmationNumberOutlined';
import { Box, Button, Chip, Pagination, Stack, Typography } from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { Link, useNavigate } from '@tanstack/react-router';
import { DateStubRow } from '~components/DateStubRow/DateStubRow';
import { EmptyState } from '~components/EmptyState/EmptyState';
import { PageHeader } from '~components/PageHeader/PageHeader';
import React from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { eventDateParts, formatEventTimeRange } from '~features/organizer/helpers/eventTime';
import { ticketKeys, ticketsApi } from '../api/ticketsApi';
import type { MyTicket } from '../types';

const Row: React.FC<{ item: MyTicket }> = ({ item }) => {
    const { day, rest } = eventDateParts(item.startsAt.utc, item.timeZoneId);
    const { ticket } = item;
    const where = [item.venueName, item.city].filter(Boolean).join(', ');
    return (
        <Box component='li' sx={{ listStyle: 'none' }}>
            <DateStubRow
                to='/tickets/$code'
                params={{ code: ticket.code }}
                day={day}
                rest={rest}
                trailing={ticket.status === 'Void' ? <Chip size='small' label='Cancelled' /> : null}
            >
                <Typography variant='subtitle1' component='h3' sx={{ fontWeight: 600 }}>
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
            </DateStubRow>
        </Box>
    );
};

const Section: React.FC<{ title: string; items: MyTicket[] }> = ({ title, items }) =>
    items.length === 0 ? null : (
        <Stack component='section' spacing={2} aria-label={title}>
            <Typography variant='h4' component='h2'>
                {title}
            </Typography>
            <Box component='ul' sx={{ p: 0, m: 0, display: 'grid', gap: 1.5 }}>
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
            <EmptyState
                icon={<ConfirmationNumberOutlined />}
                title='No tickets yet'
                description='Tickets appear here once a booking is confirmed, one for each person.'
                actions={
                    <Button component={Link} to='/events' variant='contained'>
                        Explore events
                    </Button>
                }
            />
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
    <Stack sx={{ maxWidth: 880 }}>
        <PageHeader
            title='My tickets'
            description='One ticket for each person you booked for. Open a ticket to show its QR code at the door.'
        />
        <QueryErrorBoundary fallbackTitle='Could not load your tickets.'>
            <SuspenseLoader minHeight={240} label='Loading tickets'>
                <TicketList page={page} />
            </SuspenseLoader>
        </QueryErrorBoundary>
    </Stack>
);

export default MyTicketsPage;
