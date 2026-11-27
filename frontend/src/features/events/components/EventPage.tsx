import {
    Alert,
    Avatar,
    Box,
    Button,
    Chip,
    CircularProgress,
    Divider,
    Link as MuiLink,
    Paper,
    Skeleton,
    Stack,
    Typography,
} from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { createLink, Link } from '@tanstack/react-router';
import React from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { toApiError } from '@/lib/apiError';
import { formatLabels } from '~features/organizer/helpers/eventLabels';
import { formatEventDateTime, formatEventTimeRange } from '~features/organizer/helpers/eventTime';
import { formatMoney } from '~features/organizer/helpers/money';
import { eventsApi, eventsQueryKeys } from '../api/eventsApi';
import { placesText } from '../helpers/eventDisplay';
import { saleStateLabels } from '../helpers/saleStates';
import type { EventAvailability, PublicEvent } from '../types';
import { EventFacts } from './EventFacts';

const RouterLink = createLink(MuiLink);

const NotFound: React.FC = () => (
    <Stack spacing={2} alignItems='flex-start'>
        <Typography variant='h1'>Event not found</Typography>
        <Typography color='text.secondary'>
            This event does not exist, or it is not open to the public any more.
        </Typography>
        <Button component={Link} to='/events' variant='contained'>
            Explore events
        </Button>
    </Stack>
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

const priceOf = (price: number | null, currency: string | null): string | null =>
    price === null || currency === null
        ? null
        : price === 0
          ? 'Free'
          : formatMoney(price, currency);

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
        <Paper variant='outlined' component='aside' aria-label='Booking' sx={{ p: 2.5 }}>
            <Stack spacing={2}>
                <Typography variant='h6' component='h2'>
                    Booking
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
                        <Stack spacing={0.5}>
                            <Typography sx={{ fontWeight: 600 }} role='status'>
                                {bookingStateText(a, event.timeZoneId)}
                            </Typography>
                            {a.placesLeft !== null && a.bookingState === 'Open' ? (
                                <Typography variant='body2' color='text.secondary'>
                                    {placesText(a.placesLeft)} for this event
                                </Typography>
                            ) : null}
                        </Stack>

                        {a.tickets.length > 0 ? (
                            <Stack
                                spacing={1}
                                component='ul'
                                aria-label='Tickets'
                                sx={{ p: 0, m: 0 }}
                            >
                                {a.tickets.map((t) => (
                                    <Box component='li' key={t.id} sx={{ listStyle: 'none' }}>
                                        <Stack
                                            direction='row'
                                            spacing={1}
                                            justifyContent='space-between'
                                        >
                                            <Typography sx={{ fontWeight: 600 }}>
                                                {t.name}
                                            </Typography>
                                            <Typography>
                                                {t.isFree
                                                    ? 'Free'
                                                    : formatMoney(t.price, t.currencyCode)}
                                            </Typography>
                                        </Stack>
                                        <Typography variant='body2' color='text.secondary'>
                                            {t.saleState === 'OnSale'
                                                ? (placesText(t.placesLeft) ?? 'On sale')
                                                : saleStateLabels[t.saleState]}
                                        </Typography>
                                    </Box>
                                ))}
                            </Stack>
                        ) : null}

                        {a.slots.length > 0 ? (
                            <Stack
                                spacing={1}
                                component='ul'
                                aria-label='Time slots'
                                sx={{ p: 0, m: 0 }}
                            >
                                {a.slots.map((s) => (
                                    <Box component='li' key={s.id} sx={{ listStyle: 'none' }}>
                                        <Stack
                                            direction='row'
                                            spacing={1}
                                            justifyContent='space-between'
                                        >
                                            <Typography sx={{ fontWeight: 600 }}>
                                                {s.name}
                                            </Typography>
                                            <Typography>
                                                {priceOf(s.price, s.currencyCode)}
                                            </Typography>
                                        </Stack>
                                        <Typography variant='body2' color='text.secondary'>
                                            {formatEventTimeRange(
                                                s.startsAt.utc,
                                                s.endsAt.utc,
                                                event.timeZoneId,
                                            )}
                                            {s.room ? ` · ${s.room}` : ''}
                                        </Typography>
                                        <Typography variant='body2' color='text.secondary'>
                                            {s.saleState === 'OnSale'
                                                ? (placesText(s.placesLeft) ?? 'On sale')
                                                : saleStateLabels[s.saleState]}
                                            {s.cancellationReason
                                                ? ` · ${s.cancellationReason}`
                                                : ''}
                                        </Typography>
                                    </Box>
                                ))}
                            </Stack>
                        ) : null}

                        <Button variant='contained' size='large' disabled>
                            Book
                        </Button>
                        <Typography variant='body2' color='text.secondary'>
                            Online booking is coming soon.
                        </Typography>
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

const EventDetails: React.FC<{ event: PublicEvent }> = ({ event }) => (
    <Stack spacing={3}>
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

        {event.coverImage ? (
            <Box
                component='img'
                src={event.coverImage.url}
                alt=''
                sx={{
                    width: '100%',
                    aspectRatio: '16 / 9',
                    maxHeight: 440,
                    objectFit: 'cover',
                    borderRadius: 1,
                }}
            />
        ) : null}

        <Box
            sx={{
                display: 'grid',
                gap: 4,
                gridTemplateColumns: { xs: '1fr', md: '1fr 340px' },
                alignItems: 'start',
            }}
        >
            <Stack component='article' spacing={3} sx={{ minWidth: 0 }}>
                <Stack spacing={1}>
                    <Stack direction='row' spacing={1} flexWrap='wrap' useFlexGap>
                        <Chip size='small' label={event.category.name} />
                        <Chip size='small' variant='outlined' label={formatLabels[event.format]} />
                    </Stack>
                    <Typography variant='h1' sx={{ wordBreak: 'break-word' }}>
                        {event.title}
                    </Typography>
                    {event.summary ? (
                        <Typography
                            variant='h6'
                            component='p'
                            color='text.secondary'
                            sx={{ fontWeight: 400 }}
                        >
                            {event.summary}
                        </Typography>
                    ) : null}
                </Stack>
                {event.organizer ? <Organizer organizer={event.organizer} /> : null}
                <EventFacts
                    timeZoneId={event.timeZoneId}
                    startsAt={event.startsAt}
                    endsAt={event.endsAt}
                    mode={event.mode}
                    venue={event.venue}
                />
                {event.description ? (
                    <Stack spacing={1}>
                        <Divider />
                        <Typography variant='h5' component='h2'>
                            About this event
                        </Typography>
                        <Typography sx={{ whiteSpace: 'pre-line' }}>{event.description}</Typography>
                    </Stack>
                ) : null}
                {event.gallery.length > 0 ? (
                    <Stack spacing={1}>
                        <Typography variant='h5' component='h2'>
                            Photos
                        </Typography>
                        <Box
                            sx={{
                                display: 'grid',
                                gap: 1,
                                gridTemplateColumns: { xs: 'repeat(2, 1fr)', sm: 'repeat(3, 1fr)' },
                            }}
                        >
                            {event.gallery.map((m, i) => (
                                <Box
                                    key={m.id}
                                    component='img'
                                    src={m.url}
                                    alt={`Photo ${i + 1} of ${event.gallery.length} from ${event.title}`}
                                    loading='lazy'
                                    sx={{
                                        width: '100%',
                                        aspectRatio: '4 / 3',
                                        objectFit: 'cover',
                                        borderRadius: 1,
                                    }}
                                />
                            ))}
                        </Box>
                    </Stack>
                ) : null}
                {event.policy ? (
                    <Stack spacing={1}>
                        <Divider />
                        <Typography variant='h5' component='h2'>
                            Cancellation policy
                        </Typography>
                        <Typography>{event.policy.summary}</Typography>
                        {event.policy.terms ? (
                            <Typography
                                variant='body2'
                                color='text.secondary'
                                sx={{ whiteSpace: 'pre-line' }}
                            >
                                {event.policy.terms}
                            </Typography>
                        ) : null}
                    </Stack>
                ) : null}
            </Stack>
            <Box sx={{ position: { md: 'sticky' }, top: { md: 88 } }}>
                <BookingPanel event={event} />
            </Box>
        </Box>
    </Stack>
);

/** The public event page (FR-DIS-05..07): everything a visitor needs to decide, and nothing private. */
export const EventPage: React.FC<{ slug: string }> = ({ slug }) => {
    const page = useQuery({
        queryKey: eventsQueryKeys.page(slug),
        queryFn: () => eventsApi.getBySlug(slug),
    });

    if (page.isPending) {
        return (
            <Box sx={{ display: 'grid', placeItems: 'center', py: 8 }}>
                <CircularProgress aria-label='Loading event' />
            </Box>
        );
    }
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
