import ArrowBackRounded from '@mui/icons-material/ArrowBackRounded';
import EventBusyOutlined from '@mui/icons-material/EventBusyOutlined';
import {
    Alert,
    Avatar,
    Box,
    Button,
    Chip,
    Link as MuiLink,
    Paper,
    Skeleton,
    Stack,
    Typography,
} from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { createLink, Link } from '@tanstack/react-router';
import React, { useEffect, useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { EmptyState } from '~components/EmptyState/EmptyState';
import { toApiError } from '@/lib/apiError';
import { radius } from '@/theme/tokens';
import { formatLabels } from '~features/organizer/helpers/eventLabels';
import { formatEventDateTime } from '~features/organizer/helpers/eventTime';
import { eventsApi, eventsQueryKeys } from '../api/eventsApi';
import { placesText } from '../helpers/eventDisplay';
import type { EventAvailability, PublicEvent } from '../types';
import { BookingSelector } from '~features/bookings/components/BookingSelector';
import { EventCover } from './EventCover';
import { EventFacts } from './EventFacts';

const RouterLink = createLink(MuiLink);

const NotFound: React.FC = () => (
    <EmptyState
        level={1}
        icon={<EventBusyOutlined />}
        title='Event not found'
        description='This event does not exist, or it is not open to the public any more.'
        actions={
            <Button component={Link} to='/events' variant='contained'>
                Explore events
            </Button>
        }
    />
);

function bookingStateText(a: EventAvailability, zone: string): string {
    switch (a.bookingState) {
        case 'Open':
            return a.isBookable ? 'Booking is open' : 'Nothing is on sale right now';
        case 'NotYetOpen':
            return a.bookingOpensAt
                ? `Booking opens ${formatEventDateTime(a.bookingOpensAt.utc, zone)}`
                : 'Booking is not open yet';
        case 'Closed':
            return 'Booking has closed';
        case 'Cancelled':
            return 'This event was cancelled';
        case 'Ended':
            return 'This event has ended';
        default:
            return 'Booking is not available';
    }
}

/** What can be booked: live from the availability endpoint (never cached). */
const BookingPanel: React.FC<{ event: PublicEvent }> = ({ event }) => {
    const live = event.status === 'Published';
    const availability = useQuery({
        queryKey: eventsQueryKeys.availability(event.id),
        queryFn: () => eventsApi.getAvailability(event.id),
        enabled: live,
        staleTime: 0,
    });
    const a = availability.data;

    return (
        <Paper
            variant='outlined'
            component='aside'
            id='booking'
            tabIndex={-1}
            aria-label='Booking'
            sx={{ p: { xs: 2.5, sm: 3 }, boxShadow: 2, scrollMarginTop: 96 }}
        >
            <Stack spacing={2.5}>
                <Typography variant='h4' component='h2'>
                    Book your place
                </Typography>
                {!live ? (
                    <Typography color='text.secondary'>
                        {event.status === 'Cancelled'
                            ? 'This event was cancelled, so it cannot be booked.'
                            : 'This event has ended.'}
                    </Typography>
                ) : availability.isPending ? (
                    <Stack spacing={1} aria-label='Loading availability'>
                        <Skeleton width='60%' />
                        <Skeleton />
                        <Skeleton />
                    </Stack>
                ) : availability.error || !a ? (
                    <Typography color='text.secondary'>
                        Live availability could not be loaded. Please try again later.
                    </Typography>
                ) : (
                    <>
                        <Stack
                            spacing={0.5}
                            sx={{ pb: 2, borderBottom: '1px dashed', borderColor: 'divider' }}
                        >
                            <Typography sx={{ fontWeight: 600 }} role='status'>
                                {bookingStateText(a, event.timeZoneId)}
                            </Typography>
                            {a.placesLeft !== null && a.bookingState === 'Open' ? (
                                <Typography variant='body2' color='text.secondary'>
                                    {placesText(a.placesLeft)} for this event
                                </Typography>
                            ) : null}
                        </Stack>

                        <BookingSelector event={event} availability={a} />
                    </>
                )}
            </Stack>
        </Paper>
    );
};

const Organizer: React.FC<{ organizer: NonNullable<PublicEvent['organizer']> }> = ({
    organizer,
}) => (
    <Stack direction='row' spacing={1.5} alignItems='center'>
        <Avatar src={organizer.logoUrl ?? undefined} alt='' sx={{ width: 40, height: 40 }}>
            {organizer.displayName.charAt(0).toUpperCase()}
        </Avatar>
        <Box>
            <Typography variant='body2' color='text.secondary'>
                Organized by
            </Typography>
            <RouterLink
                to='/organizers/$organizerId'
                params={{ organizerId: organizer.id }}
                sx={{ fontWeight: 600, display: 'block' }}
            >
                {organizer.displayName}
            </RouterLink>
        </Box>
    </Stack>
);

const Section: React.FC<{ id: string; title: string; children: React.ReactNode }> = ({
    id,
    title,
    children,
}) => (
    <Stack component='section' spacing={1.5} aria-labelledby={id}>
        <Typography id={id} variant='h4' component='h2'>
            {title}
        </Typography>
        {children}
    </Stack>
);

/**
 * Phones and small tablets: the booking panel sits below the details, so a bar at the bottom of
 * the screen takes people straight to it. It steps aside while the panel itself is on screen.
 */
const JumpToBooking: React.FC = () => {
    const [panelVisible, setPanelVisible] = useState(false);
    useEffect(() => {
        const panel = document.getElementById('booking');
        if (!panel || typeof IntersectionObserver === 'undefined') return;
        const observer = new IntersectionObserver(([entry]) =>
            setPanelVisible(entry?.isIntersecting ?? false),
        );
        observer.observe(panel);
        return () => observer.disconnect();
    }, []);
    const jump = () => {
        const panel = document.getElementById('booking');
        panel?.scrollIntoView({ behavior: 'smooth', block: 'start' });
        panel?.focus({ preventScroll: true });
    };
    return (
        <Box
            sx={{
                display: { xs: panelVisible ? 'none' : 'block', md: 'none' },
                position: 'fixed',
                insetInline: 0,
                bottom: 0,
                zIndex: (t) => t.zIndex.appBar,
                px: 2,
                pt: 1.5,
                pb: 'calc(12px + env(safe-area-inset-bottom))',
                bgcolor: 'background.paper',
                borderTop: 1,
                borderColor: 'divider',
                boxShadow: 4,
                displayPrint: 'none',
            }}
        >
            <Button variant='contained' size='large' fullWidth onClick={jump}>
                See tickets and book
            </Button>
        </Box>
    );
};

const EventDetails: React.FC<{ event: PublicEvent }> = ({ event }) => {
    const live = event.status === 'Published';
    return (
        <Stack spacing={{ xs: 3, md: 4 }} sx={{ pb: { xs: live ? 10 : 0, md: 0 } }}>
            <Box>
                <Button
                    component={Link}
                    to='/events'
                    size='small'
                    startIcon={<ArrowBackRounded />}
                    sx={{ ml: -1.5, color: 'text.secondary' }}
                >
                    All events
                </Button>
            </Box>

            {event.status === 'Cancelled' ? (
                <Alert severity='warning' role='status'>
                    <strong>This event has been cancelled.</strong>
                    {event.cancellationReason ? ` ${event.cancellationReason}` : ''}
                </Alert>
            ) : event.status === 'Completed' ? (
                <Alert severity='info' role='status'>
                    This event has ended.
                </Alert>
            ) : null}

            <Stack spacing={1.5} sx={{ maxWidth: 860 }}>
                <Stack direction='row' spacing={1} flexWrap='wrap' useFlexGap>
                    <Chip size='small' label={event.category.name} />
                    <Chip size='small' variant='outlined' label={formatLabels[event.format]} />
                </Stack>
                <Typography
                    variant='h1'
                    sx={{
                        wordBreak: 'break-word',
                        fontSize: 'clamp(2.25rem, 1.5rem + 2.8vw, 3.75rem)',
                        lineHeight: 1.04,
                    }}
                >
                    {event.title}
                </Typography>
                {event.summary ? (
                    <Typography
                        component='p'
                        color='text.secondary'
                        sx={{ fontSize: { xs: '1.0625rem', md: '1.25rem' }, maxWidth: '60ch' }}
                    >
                        {event.summary}
                    </Typography>
                ) : null}
            </Stack>

            <EventCover
                url={event.coverImage?.url ?? null}
                startsAtUtc={event.startsAt.utc}
                timeZoneId={event.timeZoneId}
                category={event.category.name}
                ratio={{ xs: '16 / 10', md: '21 / 9' }}
                eager
                sx={{ borderRadius: `${radius.xl}px`, maxHeight: 520 }}
            />

            <Box
                sx={{
                    display: 'grid',
                    gap: { xs: 4, md: 6 },
                    gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: 'minmax(0, 1fr) 380px' },
                    alignItems: 'start',
                }}
            >
                <Stack component='article' spacing={{ xs: 4, md: 5 }} sx={{ minWidth: 0 }}>
                    <Paper variant='outlined' sx={{ p: { xs: 2.5, sm: 3 } }}>
                        <Stack spacing={2.5}>
                            <EventFacts
                                timeZoneId={event.timeZoneId}
                                startsAt={event.startsAt}
                                endsAt={event.endsAt}
                                mode={event.mode}
                                venue={event.venue}
                            />
                            {event.organizer ? (
                                <Box sx={{ pt: 2.5, borderTop: 1, borderColor: 'divider' }}>
                                    <Organizer organizer={event.organizer} />
                                </Box>
                            ) : null}
                        </Stack>
                    </Paper>
                    {event.description ? (
                        <Section id='event-about' title='About this event'>
                            <Typography sx={{ whiteSpace: 'pre-line', maxWidth: '68ch' }}>
                                {event.description}
                            </Typography>
                        </Section>
                    ) : null}
                    {event.gallery.length > 0 ? (
                        <Section id='event-photos' title='Photos'>
                            <Box
                                sx={{
                                    display: 'grid',
                                    gap: 1.5,
                                    gridTemplateColumns: {
                                        xs: 'repeat(2, minmax(0, 1fr))',
                                        sm: 'repeat(3, minmax(0, 1fr))',
                                    },
                                }}
                            >
                                {event.gallery.map((m, i) => (
                                    <Box
                                        key={m.id}
                                        component='img'
                                        src={m.url}
                                        alt={`Photo ${i + 1} of ${event.gallery.length} from ${event.title}`}
                                        loading='lazy'
                                        decoding='async'
                                        sx={{
                                            width: '100%',
                                            aspectRatio: '4 / 3',
                                            objectFit: 'cover',
                                            borderRadius: `${radius.md}px`,
                                        }}
                                    />
                                ))}
                            </Box>
                        </Section>
                    ) : null}
                    {event.policy ? (
                        <Section id='event-policy' title='Cancellation policy'>
                            <Typography sx={{ maxWidth: '68ch' }}>
                                {event.policy.summary}
                            </Typography>
                            {event.policy.terms ? (
                                <Typography
                                    variant='body2'
                                    color='text.secondary'
                                    sx={{ whiteSpace: 'pre-line', maxWidth: '68ch' }}
                                >
                                    {event.policy.terms}
                                </Typography>
                            ) : null}
                        </Section>
                    ) : null}
                </Stack>
                <Box sx={{ position: { md: 'sticky' }, top: { md: 92 } }}>
                    <BookingPanel event={event} />
                </Box>
            </Box>
            {live ? <JumpToBooking /> : null}
        </Stack>
    );
};

/** Placeholder in the page's own shape while the event loads, so nothing jumps when it arrives. */
const EventSkeleton: React.FC = () => (
    <Stack spacing={4} role='status' aria-label='Loading event'>
        <Stack spacing={1.5} sx={{ maxWidth: 860 }}>
            <Skeleton width={160} height={28} />
            <Skeleton width='80%' height={64} />
            <Skeleton width='55%' />
        </Stack>
        <Skeleton
            variant='rectangular'
            sx={{
                borderRadius: `${radius.xl}px`,
                aspectRatio: { xs: '16 / 10', md: '21 / 9' },
                height: 'auto',
            }}
        />
        <Box sx={{ display: 'grid', gap: 6, gridTemplateColumns: { xs: '1fr', md: '1fr 380px' } }}>
            <Skeleton variant='rounded' height={180} />
            <Skeleton
                variant='rounded'
                height={280}
                sx={{ display: { xs: 'none', md: 'block' } }}
            />
        </Box>
    </Stack>
);

/** The public event page (FR-DIS-05..07): everything a visitor needs to decide, and nothing private. */
export const EventPage: React.FC<{ slug: string }> = ({ slug }) => {
    const page = useQuery({
        queryKey: eventsQueryKeys.page(slug),
        queryFn: () => eventsApi.getBySlug(slug),
    });

    if (page.isPending) return <EventSkeleton />;
    if (page.error) {
        return toApiError(page.error).status === 404 ? (
            <NotFound />
        ) : (
            <Stack spacing={2} alignItems='flex-start'>
                <ApiErrorAlert error={page.error} />
                <Button onClick={() => void page.refetch()}>Try again</Button>
            </Stack>
        );
    }
    return <EventDetails event={page.data} />;
};

export default EventPage;
