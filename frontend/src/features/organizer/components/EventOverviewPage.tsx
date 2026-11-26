import ArrowBackOutlined from '@mui/icons-material/ArrowBackOutlined';
import CheckCircleOutlined from '@mui/icons-material/CheckCircleOutlined';
import ErrorOutlineOutlined from '@mui/icons-material/ErrorOutlineOutlined';
import {
    Alert,
    Button,
    Card,
    CardContent,
    Chip,
    List,
    ListItem,
    ListItemIcon,
    ListItemText,
    Stack,
    Typography,
} from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import React from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { organizerEventKeys, organizerEventsApi } from '../api/organizerEventsApi';
import {
    bookingModelOptions,
    formatLabels,
    modeLabels,
    statusColors,
    statusLabels,
} from '../helpers/eventLabels';
import { formatEventDateTime } from '../helpers/eventTime';
import type { OrganizerEvent } from '../types';

const Fact: React.FC<{ label: string; children: React.ReactNode }> = ({ label, children }) => (
    <Stack direction={{ xs: 'column', sm: 'row' }} spacing={{ xs: 0, sm: 2 }}>
        <Typography color='text.secondary' sx={{ minWidth: 160 }}>
            {label}
        </Typography>
        <Typography component='div'>{children}</Typography>
    </Stack>
);

/** What still blocks publishing, straight from the server's checks. */
export const PublishChecklist: React.FC<{ event: OrganizerEvent }> = ({ event }) => {
    if (event.status !== 'Draft' && event.status !== 'Unpublished') {
        return null;
    }
    if (event.missingForPublish.length === 0) {
        return (
            <Alert severity='success' icon={<CheckCircleOutlined />}>
                Ready to publish.
            </Alert>
        );
    }
    return (
        <Card variant='outlined'>
            <CardContent>
                <Typography variant='h6' component='h2'>
                    Before you can publish
                </Typography>
                <List dense aria-label='Still needed before publishing'>
                    {event.missingForPublish.map((item) => (
                        <ListItem key={item} disableGutters>
                            <ListItemIcon sx={{ minWidth: 36 }}>
                                <ErrorOutlineOutlined color='warning' fontSize='small' />
                            </ListItemIcon>
                            <ListItemText primary={item} />
                        </ListItem>
                    ))}
                </List>
            </CardContent>
        </Card>
    );
};

const EventOverview: React.FC<{ eventId: string }> = ({ eventId }) => {
    const { data: event } = useSuspenseQuery({
        queryKey: organizerEventKeys.detail(eventId),
        queryFn: () => organizerEventsApi.get(eventId),
    });
    const zone = event.timeZoneId;

    return (
        <Stack spacing={3}>
            <Stack spacing={1}>
                <Stack direction='row' spacing={1.5} alignItems='center' flexWrap='wrap' useFlexGap>
                    <Typography variant='h1'>{event.title}</Typography>
                    <Chip
                        label={statusLabels[event.status]}
                        color={statusColors[event.status]}
                        variant={event.status === 'Draft' ? 'outlined' : 'filled'}
                    />
                </Stack>
                {event.summary ? (
                    <Typography color='text.secondary'>{event.summary}</Typography>
                ) : null}
            </Stack>

            <PublishChecklist event={event} />

            <Card>
                <CardContent>
                    <Stack spacing={1.5}>
                        <Fact label='Starts'>{formatEventDateTime(event.startsAt.utc, zone)}</Fact>
                        <Fact label='Ends'>{formatEventDateTime(event.endsAt.utc, zone)}</Fact>
                        <Fact label='Category'>{event.category.name}</Fact>
                        <Fact label='Format'>{formatLabels[event.format]}</Fact>
                        <Fact label='Where'>{modeLabels[event.mode]}</Fact>
                        <Fact label='Attendees book'>
                            {bookingModelOptions.find((o) => o.value === event.bookingModel)?.label}
                        </Fact>
                        <Fact label='Overall capacity'>
                            {event.capacity === null
                                ? 'No overall limit'
                                : event.capacity.toLocaleString()}
                        </Fact>
                    </Stack>
                </CardContent>
            </Card>
        </Stack>
    );
};

export const EventOverviewPage: React.FC<{ eventId: string }> = ({ eventId }) => (
    <Stack spacing={2} sx={{ maxWidth: 880 }}>
        <Button
            component={Link}
            to='/organizer/events'
            startIcon={<ArrowBackOutlined />}
            sx={{ alignSelf: 'flex-start' }}
        >
            My events
        </Button>
        <QueryErrorBoundary fallbackTitle='Could not load this event.'>
            <SuspenseLoader minHeight={320} label='Loading event'>
                <EventOverview eventId={eventId} />
            </SuspenseLoader>
        </QueryErrorBoundary>
    </Stack>
);

export default EventOverviewPage;
