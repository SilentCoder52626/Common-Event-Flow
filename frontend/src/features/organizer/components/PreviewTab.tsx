import EventOutlined from '@mui/icons-material/EventOutlined';
import LanguageOutlined from '@mui/icons-material/LanguageOutlined';
import PlaceOutlined from '@mui/icons-material/PlaceOutlined';
import { Alert, Box, Chip, Divider, Stack, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import React from 'react';
import { eventsApi, eventsQueryKeys } from '~features/events/api/eventsApi';
import { saleStateLabels } from '~features/events/helpers/saleStates';
import { organizerProfileApi, organizerProfileKeys } from '../api/organizerProfileApi';
import { slotKeys, slotsApi } from '../api/slotsApi';
import { ticketKeys, ticketsApi } from '../api/ticketsApi';
import { formatLabels } from '../helpers/eventLabels';
import { formatEventTimeRange } from '../helpers/eventTime';
import { countryName } from '../helpers/locationForm';
import { formatMoney } from '../helpers/money';
import type { OrganizerEvent } from '../types';

const Line: React.FC<{ icon: React.ReactNode; children: React.ReactNode }> = ({
    icon,
    children,
}) => (
    <Stack direction='row' spacing={1.5} alignItems='flex-start'>
        <Box sx={{ color: 'text.secondary', pt: 0.25 }} aria-hidden>
            {icon}
        </Box>
        <Box>{children}</Box>
    </Stack>
);

const placesText = (left: number | null | undefined): string | null =>
    left === null || left === undefined
        ? null
        : left === 0
          ? 'No places left'
          : `${left.toLocaleString()} left`;

/**
 * The event roughly as attendees will see it. Built only from public facts: the online join link
 * and other organizer-only details are never shown here. Live places come from the public
 * availability endpoint once the event is published.
 */
export const PreviewTab: React.FC<{ event: OrganizerEvent }> = ({ event }) => {
    const usesTickets = event.bookingModel !== 'SlotsOnly';
    const usesSlots = event.bookingModel !== 'TicketsOnly';
    const isPublic =
        event.status === 'Published' ||
        event.status === 'Cancelled' ||
        event.status === 'Completed';
    const profile = useQuery({
        queryKey: organizerProfileKeys.mine,
        queryFn: organizerProfileApi.getMine,
    });
    const tickets = useQuery({
        queryKey: ticketKeys.list(event.id),
        queryFn: () => ticketsApi.list(event.id),
        enabled: usesTickets,
    });
    const slots = useQuery({
        queryKey: slotKeys.list(event.id),
        queryFn: () => slotsApi.list(event.id),
        enabled: usesSlots,
    });
    const availability = useQuery({
        queryKey: eventsQueryKeys.availability(event.id),
        queryFn: () => eventsApi.getAvailability(event.id),
        enabled: isPublic,
        staleTime: 0,
    });
    const live = availability.data;
    const publicTickets = (tickets.data ?? []).filter(
        (t) => t.status !== 'Hidden' && t.status !== 'Inactive',
    );
    const venue = event.venue;

    return (
        <Stack spacing={3}>
            {isPublic ? null : (
                <Alert severity='info' role='note'>
                    Preview: only you can see this event until you publish it. Places left appear
                    once it is published.
                </Alert>
            )}

            <Stack component='article' aria-label='Event preview' spacing={3}>
                {event.coverImage ? (
                    <Box
                        component='img'
                        src={event.coverImage.url}
                        alt=''
                        sx={{
                            width: '100%',
                            aspectRatio: '16 / 9',
                            objectFit: 'cover',
                            borderRadius: 1,
                        }}
                    />
                ) : null}
                <Stack spacing={1}>
                    <Typography variant='overline' color='text.secondary'>
                        {event.category.name} · {formatLabels[event.format]}
                    </Typography>
                    <Typography variant='h2' component='h2'>
                        {event.title}
                    </Typography>
                    {event.summary ? (
                        <Typography color='text.secondary'>{event.summary}</Typography>
                    ) : null}
                    {profile.data ? (
                        <Typography variant='body2'>
                            Organized by {profile.data.displayName}
                        </Typography>
                    ) : null}
                </Stack>

                <Stack spacing={1.5}>
                    <Line icon={<EventOutlined fontSize='small' />}>
                        <Typography>
                            {formatEventTimeRange(
                                event.startsAt.utc,
                                event.endsAt.utc,
                                event.timeZoneId,
                            )}
                        </Typography>
                    </Line>
                    {venue && event.mode !== 'Online' ? (
                        <Line icon={<PlaceOutlined fontSize='small' />}>
                            <Typography>{venue.venueName}</Typography>
                            <Typography variant='body2' color='text.secondary'>
                                {[
                                    venue.addressLine,
                                    venue.city,
                                    venue.region,
                                    countryName(venue.countryCode) ?? venue.countryCode,
                                ]
                                    .filter(Boolean)
                                    .join(', ')}
                            </Typography>
                            {venue.instructions ? (
                                <Typography variant='body2' color='text.secondary'>
                                    {venue.instructions}
                                </Typography>
                            ) : null}
                        </Line>
                    ) : null}
                    {event.mode !== 'Physical' ? (
                        <Line icon={<LanguageOutlined fontSize='small' />}>
                            <Typography>Online</Typography>
                            <Typography variant='body2' color='text.secondary'>
                                Join details are sent to attendees after booking.
                            </Typography>
                        </Line>
                    ) : null}
                </Stack>

                {event.description ? (
                    <Typography sx={{ whiteSpace: 'pre-line' }}>{event.description}</Typography>
                ) : null}

                {usesTickets ? (
                    <Stack spacing={1.5}>
                        <Divider />
                        <Typography variant='h6' component='h3'>
                            Tickets
                        </Typography>
                        {publicTickets.length === 0 ? (
                            <Typography color='text.secondary'>No tickets yet.</Typography>
                        ) : (
                            <Stack
                                component='ul'
                                spacing={1}
                                sx={{ p: 0, m: 0 }}
                                aria-label='Tickets in preview'
                            >
                                {publicTickets.map((t) => {
                                    const state = live?.tickets.find((x) => x.id === t.id);
                                    return (
                                        <Stack
                                            key={t.id}
                                            component='li'
                                            direction='row'
                                            spacing={1}
                                            alignItems='center'
                                            sx={{ listStyle: 'none' }}
                                            flexWrap='wrap'
                                            useFlexGap
                                        >
                                            <Typography sx={{ fontWeight: 600 }}>
                                                {t.name}
                                            </Typography>
                                            <Typography>
                                                {t.isFree
                                                    ? 'Free'
                                                    : formatMoney(t.price, t.currencyCode)}
                                            </Typography>
                                            {state ? (
                                                <Chip
                                                    size='small'
                                                    label={saleStateLabels[state.saleState]}
                                                />
                                            ) : null}
                                            {state ? (
                                                <Typography variant='body2' color='text.secondary'>
                                                    {placesText(state.placesLeft)}
                                                </Typography>
                                            ) : null}
                                        </Stack>
                                    );
                                })}
                            </Stack>
                        )}
                    </Stack>
                ) : null}

                {usesSlots ? (
                    <Stack spacing={1.5}>
                        <Divider />
                        <Typography variant='h6' component='h3'>
                            Time slots
                        </Typography>
                        {(slots.data ?? []).length === 0 ? (
                            <Typography color='text.secondary'>No time slots yet.</Typography>
                        ) : (
                            <Stack
                                component='ul'
                                spacing={1}
                                sx={{ p: 0, m: 0 }}
                                aria-label='Time slots in preview'
                            >
                                {(slots.data ?? []).map((s) => {
                                    const state = live?.slots.find((x) => x.id === s.id);
                                    return (
                                        <Stack
                                            key={s.id}
                                            component='li'
                                            spacing={0.25}
                                            sx={{ listStyle: 'none' }}
                                        >
                                            <Stack
                                                direction='row'
                                                spacing={1}
                                                alignItems='center'
                                                flexWrap='wrap'
                                                useFlexGap
                                            >
                                                <Typography sx={{ fontWeight: 600 }}>
                                                    {s.name}
                                                </Typography>
                                                {s.price !== null && s.currencyCode ? (
                                                    <Typography>
                                                        {s.price === 0
                                                            ? 'Free'
                                                            : formatMoney(s.price, s.currencyCode)}
                                                    </Typography>
                                                ) : null}
                                                {s.status === 'Cancelled' ? (
                                                    <Chip
                                                        size='small'
                                                        color='error'
                                                        label='Cancelled'
                                                    />
                                                ) : state ? (
                                                    <Chip
                                                        size='small'
                                                        label={saleStateLabels[state.saleState]}
                                                    />
                                                ) : null}
                                                {state && s.status !== 'Cancelled' ? (
                                                    <Typography
                                                        variant='body2'
                                                        color='text.secondary'
                                                    >
                                                        {placesText(state.placesLeft)}
                                                    </Typography>
                                                ) : null}
                                            </Stack>
                                            <Typography variant='body2' color='text.secondary'>
                                                {formatEventTimeRange(
                                                    s.startsAt.utc,
                                                    s.endsAt.utc,
                                                    event.timeZoneId,
                                                )}
                                                {s.room ? ` · ${s.room}` : ''}
                                            </Typography>
                                        </Stack>
                                    );
                                })}
                            </Stack>
                        )}
                    </Stack>
                ) : null}

                {event.policy ? (
                    <Stack spacing={1}>
                        <Divider />
                        <Typography variant='h6' component='h3'>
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
        </Stack>
    );
};

export default PreviewTab;
