import InsightsOutlined from '@mui/icons-material/InsightsOutlined';
import QrCodeScannerOutlined from '@mui/icons-material/QrCodeScannerOutlined';
import CheckCircleOutlined from '@mui/icons-material/CheckCircleOutlined';
import ErrorOutlineOutlined from '@mui/icons-material/ErrorOutlineOutlined';
import {
    Alert,
    AlertTitle,
    Box,
    Button,
    Card,
    CardContent,
    Chip,
    List,
    ListItem,
    ListItemIcon,
    ListItemText,
    Stack,
    Tab,
    Tabs,
    Typography,
    useMediaQuery,
} from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import { useQuery, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import { useNavigate } from '@tanstack/react-router';
import React, { useMemo, useState } from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { BackLink } from '~components/BackLink/BackLink';
import { ButtonLink } from '~components/ButtonLink/ButtonLink';
import { organizerEventKeys, organizerEventsApi } from '../api/organizerEventsApi';
import { organizerProfileApi, organizerProfileKeys } from '../api/organizerProfileApi';
import { fromEvent, lockedAfterPublish, toUpdateRequest } from '../helpers/eventForm';
import { statusColors, statusLabels } from '../helpers/eventLabels';
import { formatEventDateTime } from '../helpers/eventTime';
import { useEventCache } from '../hooks/useEventCache';
import type { OrganizerEvent } from '../types';
import type { WorkspaceTab } from '../helpers/workspaceTabs';
import { EventDetailsForm } from './EventDetailsForm';
import { EventLocationForm } from './EventLocationForm';
import { EventStatusActions } from './EventStatusActions';
import { OrganizerProfileDialog } from './OrganizerProfileDialog';
import { AttendeeFormTab } from './AttendeeFormTab';
import { MediaTab } from './MediaTab';
import { PolicyTab } from './PolicyTab';
import { CancellationProgress } from './CancellationProgress';
import { PreviewTab } from './PreviewTab';
import { SlotsTab } from './SlotsTab';
import { TicketsTab } from './TicketsTab';

const isFinal = (event: OrganizerEvent): boolean =>
    event.status === 'Cancelled' || event.status === 'Completed';

/** An administrator's hold on the event, and their reason (FR-ADM-03). Nothing when there is none. */
const ModerationNotice: React.FC<{ event: OrganizerEvent }> = ({ event }) => {
    if (event.moderation === 'None') return null;
    const suspended = event.moderation === 'Suspended';
    return (
        <Alert severity={suspended ? 'error' : 'warning'} role='status'>
            <AlertTitle>
                {suspended
                    ? 'Suspended by an administrator'
                    : 'Hidden from search by an administrator'}
            </AlertTitle>
            {suspended
                ? 'The event is off the public site and cannot be booked, and it cannot be published again until the suspension is lifted. Tickets already issued stay valid.'
                : 'The event is left out of search and listings. People with its link can still see and book it.'}
            {event.moderationReason ? ` Reason: ${event.moderationReason}` : null}
        </Alert>
    );
};

/** Where the event stands: what blocks publishing, or what its current status means. */
const StatusPanel: React.FC<{ event: OrganizerEvent }> = ({ event }) => {
    const [profileOpen, setProfileOpen] = useState(false);
    const profile = useQuery({
        queryKey: organizerProfileKeys.mine,
        queryFn: organizerProfileApi.getMine,
    });

    if (event.status === 'Published') {
        return (
            <Alert severity='success' role='status'>
                Live: the event is public and taking bookings within its booking window.
            </Alert>
        );
    }
    if (event.status === 'Cancelled') {
        return (
            <Stack spacing={3}>
                <Alert severity='error' role='status'>
                    Cancelled{event.cancellationReason ? `: ${event.cancellationReason}` : '.'} It
                    can no longer be changed.
                </Alert>
                <CancellationProgress eventId={event.id} />
            </Stack>
        );
    }
    if (event.status === 'Completed') {
        return (
            <Alert severity='info' role='status'>
                Completed. The event can no longer be changed.
            </Alert>
        );
    }

    const needsProfile = profile.data === null;
    const missing = event.missingForPublish;
    if (missing.length === 0 && !needsProfile) {
        return (
            <Alert severity='success' role='status' icon={<CheckCircleOutlined />}>
                {event.status === 'Unpublished'
                    ? 'Hidden from the public. Ready to publish again.'
                    : 'Ready to publish.'}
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
                    {needsProfile ? (
                        <ListItem
                            disableGutters
                            secondaryAction={
                                <Button size='small' onClick={() => setProfileOpen(true)}>
                                    Create profile
                                </Button>
                            }
                        >
                            <ListItemIcon sx={{ minWidth: 36 }}>
                                <ErrorOutlineOutlined color='warning' fontSize='small' />
                            </ListItemIcon>
                            <ListItemText primary='Create your organizer profile; it is shown on the public event page.' />
                        </ListItem>
                    ) : null}
                    {missing.map((item) => (
                        <ListItem key={item} disableGutters>
                            <ListItemIcon sx={{ minWidth: 36 }}>
                                <ErrorOutlineOutlined color='warning' fontSize='small' />
                            </ListItemIcon>
                            <ListItemText primary={item} />
                        </ListItem>
                    ))}
                </List>
            </CardContent>
            <OrganizerProfileDialog open={profileOpen} onClose={() => setProfileOpen(false)} />
        </Card>
    );
};

const DetailsTab: React.FC<{ event: OrganizerEvent }> = ({ event }) => {
    const queryClient = useQueryClient();
    const cacheEvent = useEventCache();
    const { showSuccess } = useMuiSnackbar();
    const values = useMemo(() => fromEvent(event), [event]);

    return (
        <EventDetailsForm
            values={values}
            submitLabel='Save changes'
            showMode={false}
            requireChanges
            readOnly={isFinal(event)}
            lockedFields={event.publishedAtUtc ? lockedAfterPublish : []}
            onSubmit={async (v) => {
                const updated = await organizerEventsApi.update(
                    event.id,
                    toUpdateRequest(v, event.version),
                );
                await cacheEvent(updated);
                showSuccess(
                    event.status === 'Published' && updated.startsAt.utc !== event.startsAt.utc
                        ? 'Saved. The new date is public now.'
                        : 'Changes saved.',
                );
            }}
            onReloadLatest={() =>
                void queryClient.invalidateQueries({
                    queryKey: organizerEventKeys.detail(event.id),
                })
            }
        />
    );
};

const railSx: SxProps<Theme> = {
    position: 'sticky',
    top: 92,
    borderRight: 0,
    '& .MuiTabs-indicator': { left: 0, right: 'auto', width: 2 },
    '& .MuiTab-root': {
        alignItems: 'flex-start',
        textAlign: 'left',
        minHeight: 44,
        px: 2,
        borderRadius: 1,
        color: 'text.secondary',
        '&:hover': { bgcolor: 'action.hover', color: 'text.primary' },
        '&.Mui-selected': { bgcolor: 'action.selected' },
    },
};

const barSx: SxProps<Theme> = { borderBottom: 1, borderColor: 'divider', mb: 2 };

const Workspace: React.FC<{ eventId: string; tab: WorkspaceTab }> = ({ eventId, tab }) => {
    const navigate = useNavigate();
    const wide = useMediaQuery((theme: Theme) => theme.breakpoints.up('md'), { noSsr: true });
    const { data: event } = useSuspenseQuery({
        queryKey: organizerEventKeys.detail(eventId),
        queryFn: () => organizerEventsApi.get(eventId),
    });

    return (
        <Stack spacing={3}>
            <Stack
                component='header'
                direction={{ xs: 'column', md: 'row' }}
                spacing={2}
                justifyContent='space-between'
                alignItems={{ xs: 'stretch', md: 'flex-end' }}
            >
                <Stack spacing={1} sx={{ minWidth: 0 }}>
                    <Chip
                        label={statusLabels[event.status]}
                        color={statusColors[event.status]}
                        variant={event.status === 'Draft' ? 'outlined' : 'filled'}
                        size='small'
                        sx={{ alignSelf: 'flex-start' }}
                    />
                    <Typography variant='h1' sx={{ overflowWrap: 'anywhere' }}>
                        {event.title}
                    </Typography>
                    <Typography color='text.secondary'>
                        {formatEventDateTime(event.startsAt.utc, event.timeZoneId)}
                    </Typography>
                </Stack>
                {event.status === 'Draft' ? null : (
                    <Stack
                        direction='row'
                        spacing={1}
                        flexWrap='wrap'
                        useFlexGap
                        sx={{ flexShrink: 0 }}
                    >
                        {event.status === 'Published' || event.status === 'Unpublished' ? (
                            <ButtonLink
                                to='/organizer/events/$eventId/check-in'
                                params={{ eventId: event.id }}
                                variant='outlined'
                                startIcon={<QrCodeScannerOutlined />}
                            >
                                Check in attendees
                            </ButtonLink>
                        ) : null}
                        <ButtonLink
                            to='/organizer/events/$eventId/report'
                            params={{ eventId: event.id }}
                            search={{}}
                            variant='outlined'
                            startIcon={<InsightsOutlined />}
                        >
                            Reports
                        </ButtonLink>
                    </Stack>
                )}
            </Stack>

            <ModerationNotice event={event} />
            <StatusPanel event={event} />
            <EventStatusActions event={event} />

            <Box
                sx={{
                    display: 'grid',
                    gap: { xs: 0, md: 4 },
                    gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: '200px minmax(0, 1fr)' },
                    alignItems: 'start',
                }}
            >
                {/* Desktop: the sections as a rail beside the panel, all visible at once. Smaller
                    screens: one row of tabs that scrolls, with arrows. */}
                <Tabs
                    value={tab}
                    orientation={wide ? 'vertical' : 'horizontal'}
                    onChange={(_, next: WorkspaceTab) =>
                        void navigate({
                            to: '/organizer/events/$eventId',
                            params: { eventId },
                            search: next === 'details' ? {} : { tab: next },
                            replace: true,
                        })
                    }
                    aria-label='Event sections'
                    sx={wide ? railSx : barSx}
                    variant='scrollable'
                    scrollButtons={wide ? false : 'auto'}
                    allowScrollButtonsMobile // phones show the arrows too, so the hidden tabs are discoverable
                >
                    <Tab
                        label='Details'
                        value='details'
                        id='tab-details'
                        aria-controls='panel-details'
                    />
                    <Tab
                        label='Location'
                        value='location'
                        id='tab-location'
                        aria-controls='panel-location'
                    />
                    <Tab
                        label='Tickets'
                        value='tickets'
                        id='tab-tickets'
                        aria-controls='panel-tickets'
                    />
                    <Tab
                        label='Time slots'
                        value='slots'
                        id='tab-slots'
                        aria-controls='panel-slots'
                    />
                    <Tab label='Images' value='media' id='tab-media' aria-controls='panel-media' />
                    <Tab
                        label='Policy'
                        value='policy'
                        id='tab-policy'
                        aria-controls='panel-policy'
                    />
                    <Tab
                        label='Attendee details'
                        value='attendees'
                        id='tab-attendees'
                        aria-controls='panel-attendees'
                    />
                    <Tab
                        label='Preview'
                        value='preview'
                        id='tab-preview'
                        aria-controls='panel-preview'
                    />
                </Tabs>
                <Card sx={{ minWidth: 0 }}>
                    <CardContent
                        role='tabpanel'
                        id={`panel-${tab}`}
                        aria-labelledby={`tab-${tab}`}
                        sx={{ p: { xs: 2.5, sm: 3.5 } }}
                    >
                        {tab === 'details' ? <DetailsTab event={event} /> : null}
                        {tab === 'location' ? (
                            <EventLocationForm event={event} readOnly={isFinal(event)} />
                        ) : null}
                        {tab === 'tickets' ? (
                            <QueryErrorBoundary fallbackTitle='Could not load the tickets.'>
                                <SuspenseLoader minHeight={200} label='Loading tickets'>
                                    <TicketsTab event={event} readOnly={isFinal(event)} />
                                </SuspenseLoader>
                            </QueryErrorBoundary>
                        ) : null}
                        {tab === 'slots' ? (
                            <QueryErrorBoundary fallbackTitle='Could not load the time slots.'>
                                <SuspenseLoader minHeight={200} label='Loading time slots'>
                                    <SlotsTab event={event} readOnly={isFinal(event)} />
                                </SuspenseLoader>
                            </QueryErrorBoundary>
                        ) : null}
                        {tab === 'media' ? (
                            <MediaTab event={event} readOnly={isFinal(event)} />
                        ) : null}
                        {tab === 'policy' ? (
                            <PolicyTab event={event} readOnly={isFinal(event)} />
                        ) : null}
                        {tab === 'attendees' ? (
                            <AttendeeFormTab event={event} readOnly={isFinal(event)} />
                        ) : null}
                        {tab === 'preview' ? <PreviewTab event={event} /> : null}
                    </CardContent>
                </Card>
            </Box>
        </Stack>
    );
};

/** One event's workspace: its status and publishing, and every editable part in tabs. */
export const EventWorkspacePage: React.FC<{ eventId: string; tab: WorkspaceTab }> = ({
    eventId,
    tab,
}) => (
    <Stack spacing={1.5} sx={{ maxWidth: 1120 }}>
        <BackLink to='/organizer/events'>My events</BackLink>
        <QueryErrorBoundary fallbackTitle='Could not load this event.'>
            <SuspenseLoader minHeight={320} label='Loading event'>
                <Workspace eventId={eventId} tab={tab} />
            </SuspenseLoader>
        </QueryErrorBoundary>
    </Stack>
);

export default EventWorkspacePage;
