import AddOutlined from '@mui/icons-material/AddOutlined';
import EventOutlined from '@mui/icons-material/EventOutlined';
import { Box, Button, Chip, Pagination, Stack, Typography } from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { Link, useNavigate } from '@tanstack/react-router';
import { DateStubRow } from '~components/DateStubRow/DateStubRow';
import { EmptyState } from '~components/EmptyState/EmptyState';
import { PageHeader } from '~components/PageHeader/PageHeader';
import React from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { organizerEventKeys, organizerEventsApi } from '../api/organizerEventsApi';
import { modeLabels, statusColors, statusLabels } from '../helpers/eventLabels';
import { eventDateParts, formatEventDateTime } from '../helpers/eventTime';
import type { OrganizerEventSummary } from '../types';

const EventRow: React.FC<{ event: OrganizerEventSummary }> = ({ event }) => {
    // The row says the full date; the stub needs no year.
    const { day, month } = eventDateParts(event.startsAt.utc, event.timeZoneId);
    return (
        <Box component='li' sx={{ listStyle: 'none' }}>
            <DateStubRow
                to='/organizer/events/$eventId'
                params={{ eventId: event.id }}
                day={day}
                rest={month}
                trailing={
                    <Chip
                        label={statusLabels[event.status]}
                        color={statusColors[event.status]}
                        size='small'
                        variant={event.status === 'Draft' ? 'outlined' : 'filled'}
                    />
                }
            >
                <Typography variant='h6' component='h2' noWrap>
                    {event.title}
                </Typography>
                <Typography variant='body2' color='text.secondary'>
                    {formatEventDateTime(event.startsAt.utc, event.timeZoneId)}
                </Typography>
                <Typography variant='body2' color='text.secondary'>
                    {event.categoryName} · {modeLabels[event.mode]}
                </Typography>
            </DateStubRow>
        </Box>
    );
};

const NoEvents: React.FC = () => (
    <EmptyState
        icon={<EventOutlined />}
        title='You have no events yet'
        description='Create a draft, add tickets or time slots, and publish it when you are ready. Nothing is public until you publish.'
        actions={
            <Button component={Link} to='/organizer/events/new' variant='contained'>
                Create your first event
            </Button>
        }
    />
);

const EventList: React.FC<{ page: number }> = ({ page }) => {
    const navigate = useNavigate();
    const { data } = useSuspenseQuery({
        queryKey: organizerEventKeys.list(page),
        queryFn: () => organizerEventsApi.list(page),
    });

    if (data.totalCount === 0) {
        return <NoEvents />;
    }

    return (
        <Stack spacing={2}>
            <Box
                component='ul'
                sx={{ p: 0, m: 0, display: 'grid', gap: 1.5 }}
                aria-label='Your events'
            >
                {data.items.map((event) => (
                    <EventRow key={event.id} event={event} />
                ))}
            </Box>
            {data.totalPages > 1 ? (
                <Pagination
                    page={data.page}
                    count={data.totalPages}
                    onChange={(_, next) =>
                        void navigate({ to: '/organizer/events', search: { page: next } })
                    }
                    sx={{ alignSelf: 'center' }}
                />
            ) : null}
        </Stack>
    );
};

/** Every event the signed-in user organizes, newest first, with its status. */
export const MyEventsPage: React.FC<{ page: number }> = ({ page }) => (
    <Stack sx={{ maxWidth: 880 }}>
        <PageHeader
            title='My events'
            description='Drafts, published and past events you organize, newest first. Open one to edit it, publish it or see its bookings.'
            actions={
                <Button
                    component={Link}
                    to='/organizer/events/new'
                    variant='contained'
                    startIcon={<AddOutlined />}
                >
                    Create event
                </Button>
            }
        />
        <QueryErrorBoundary fallbackTitle='Could not load your events.'>
            <SuspenseLoader minHeight={240} label='Loading your events'>
                <EventList page={page} />
            </SuspenseLoader>
        </QueryErrorBoundary>
    </Stack>
);

export default MyEventsPage;
