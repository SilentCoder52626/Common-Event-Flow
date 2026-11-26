import AddOutlined from '@mui/icons-material/AddOutlined';
import EventOutlined from '@mui/icons-material/EventOutlined';
import {
    Button,
    Card,
    CardActionArea,
    type CardActionAreaProps,
    CardContent,
    Chip,
    Pagination,
    Stack,
    Typography,
} from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { createLink, Link, useNavigate } from '@tanstack/react-router';
import React from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { organizerEventKeys, organizerEventsApi } from '../api/organizerEventsApi';
import { modeLabels, statusColors, statusLabels } from '../helpers/eventLabels';
import { formatEventDateTime } from '../helpers/eventTime';
import type { OrganizerEventSummary } from '../types';

/** A card that is a real link (typed route params, middle-click and preloading work). */
const CardActionLink = createLink(
    React.forwardRef<HTMLAnchorElement, CardActionAreaProps<'a'>>((props, ref) => (
        <CardActionArea component='a' ref={ref} {...props} />
    )),
);

const EventCard: React.FC<{ event: OrganizerEventSummary }> = ({ event }) => (
    <Card component='li' sx={{ listStyle: 'none' }}>
        <CardActionLink to='/organizer/events/$eventId' params={{ eventId: event.id }}>
            <CardContent>
                <Stack
                    direction={{ xs: 'column', sm: 'row' }}
                    spacing={1}
                    justifyContent='space-between'
                    alignItems={{ sm: 'center' }}
                >
                    <Stack spacing={0.5} sx={{ minWidth: 0 }}>
                        <Typography variant='h6' component='h2' noWrap>
                            {event.title}
                        </Typography>
                        <Typography variant='body2' color='text.secondary'>
                            {formatEventDateTime(event.startsAt.utc, event.timeZoneId)}
                        </Typography>
                        <Typography variant='body2' color='text.secondary'>
                            {event.categoryName} · {modeLabels[event.mode]}
                        </Typography>
                    </Stack>
                    <Chip
                        label={statusLabels[event.status]}
                        color={statusColors[event.status]}
                        size='small'
                        variant={event.status === 'Draft' ? 'outlined' : 'filled'}
                        sx={{ alignSelf: { xs: 'flex-start', sm: 'center' } }}
                    />
                </Stack>
            </CardContent>
        </CardActionLink>
    </Card>
);

const EmptyState: React.FC = () => (
    <Card variant='outlined'>
        <CardContent>
            <Stack spacing={2} alignItems='center' sx={{ py: 4, textAlign: 'center' }}>
                <EventOutlined sx={{ fontSize: 48, color: 'text.secondary' }} aria-hidden />
                <Typography variant='h6' component='h2'>
                    You have no events yet
                </Typography>
                <Typography color='text.secondary' sx={{ maxWidth: 420 }}>
                    Create a draft, add tickets or time slots, and publish it when you are ready.
                    Nothing is public until you publish.
                </Typography>
                <Button component={Link} to='/organizer/events/new' variant='contained'>
                    Create your first event
                </Button>
            </Stack>
        </CardContent>
    </Card>
);

const EventList: React.FC<{ page: number }> = ({ page }) => {
    const navigate = useNavigate();
    const { data } = useSuspenseQuery({
        queryKey: organizerEventKeys.list(page),
        queryFn: () => organizerEventsApi.list(page),
    });

    if (data.totalCount === 0) {
        return <EmptyState />;
    }

    return (
        <Stack spacing={2}>
            <Stack component='ul' spacing={1.5} sx={{ p: 0, m: 0 }} aria-label='Your events'>
                {data.items.map((event) => (
                    <EventCard key={event.id} event={event} />
                ))}
            </Stack>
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
    <Stack spacing={3} sx={{ maxWidth: 880 }}>
        <Stack
            direction='row'
            justifyContent='space-between'
            alignItems='center'
            flexWrap='wrap'
            useFlexGap
            spacing={2}
        >
            <Typography variant='h1'>My events</Typography>
            <Button
                component={Link}
                to='/organizer/events/new'
                variant='contained'
                startIcon={<AddOutlined />}
            >
                Create event
            </Button>
        </Stack>
        <QueryErrorBoundary fallbackTitle='Could not load your events.'>
            <SuspenseLoader minHeight={240} label='Loading your events'>
                <EventList page={page} />
            </SuspenseLoader>
        </QueryErrorBoundary>
    </Stack>
);

export default MyEventsPage;
