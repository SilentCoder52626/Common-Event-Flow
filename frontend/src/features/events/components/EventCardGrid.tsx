import EventOutlined from '@mui/icons-material/EventOutlined';
import {
    Box,
    Card,
    CardActionArea,
    type CardActionAreaProps,
    CardContent,
    Chip,
    Skeleton,
    Stack,
    Typography,
} from '@mui/material';
import { createLink } from '@tanstack/react-router';
import React from 'react';
import { formatEventShort } from '~features/organizer/helpers/eventTime';
import { cardPlace, cardPrice } from '../helpers/eventDisplay';
import type { EventCard } from '../types';

/** The whole card is one real link (middle-click, preloading and typed params work). */
const CardLink = createLink(
    React.forwardRef<HTMLAnchorElement, CardActionAreaProps<'a'>>((props, ref) => (
        <CardActionArea component='a' ref={ref} {...props} />
    )),
);

const grid = {
    display: 'grid',
    gap: 2,
    gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, 1fr)', md: 'repeat(3, 1fr)' },
    p: 0,
    m: 0,
    listStyle: 'none',
} as const;

const Cover: React.FC<{ url: string | null }> = ({ url }) =>
    url ? (
        <Box
            component='img'
            src={url}
            alt=''
            loading='lazy'
            sx={{ width: '100%', aspectRatio: '16 / 9', objectFit: 'cover', display: 'block' }}
        />
    ) : (
        <Box
            aria-hidden
            sx={{
                aspectRatio: '16 / 9',
                display: 'grid',
                placeItems: 'center',
                bgcolor: 'action.hover',
                color: 'text.disabled',
            }}
        >
            <EventOutlined sx={{ fontSize: 40 }} />
        </Box>
    );

export const EventCardItem: React.FC<{ event: EventCard }> = ({ event }) => {
    const price = cardPrice(event);
    return (
        <Card component='li' variant='outlined' sx={{ display: 'flex' }}>
            <CardLink
                to='/events/$slug'
                params={{ slug: event.slug }}
                sx={{ display: 'flex', flexDirection: 'column', alignItems: 'stretch' }}
            >
                <Cover url={event.coverImageUrl} />
                <CardContent sx={{ flex: 1, width: '100%' }}>
                    <Stack spacing={0.75}>
                        <Typography variant='body2' color='primary' sx={{ fontWeight: 600 }}>
                            {formatEventShort(event.startsAt.utc, event.timeZoneId)}
                        </Typography>
                        <Typography
                            variant='h6'
                            component='h3'
                            sx={{
                                lineHeight: 1.3,
                                display: '-webkit-box',
                                WebkitLineClamp: 2,
                                WebkitBoxOrient: 'vertical',
                                overflow: 'hidden',
                            }}
                        >
                            {event.title}
                        </Typography>
                        <Typography variant='body2' color='text.secondary'>
                            {cardPlace(event)} · {event.category.name}
                        </Typography>
                        {event.organizerName ? (
                            <Typography variant='body2' color='text.secondary'>
                                By {event.organizerName}
                            </Typography>
                        ) : null}
                        <Stack
                            direction='row'
                            spacing={1}
                            alignItems='center'
                            sx={{ pt: 0.5 }}
                            flexWrap='wrap'
                            useFlexGap
                        >
                            {price ? (
                                <Typography sx={{ fontWeight: 600 }}>{price}</Typography>
                            ) : null}
                            {event.hasAvailability ? (
                                <Chip
                                    size='small'
                                    color='success'
                                    variant='outlined'
                                    label='Booking open'
                                />
                            ) : null}
                        </Stack>
                    </Stack>
                </CardContent>
            </CardLink>
        </Card>
    );
};

/** Cards in a responsive grid, as a labelled list. */
export const EventCardGrid: React.FC<{ events: EventCard[]; label: string }> = ({
    events,
    label,
}) => (
    <Box component='ul' aria-label={label} sx={grid}>
        {events.map((e) => (
            <EventCardItem key={e.id} event={e} />
        ))}
    </Box>
);

/** Placeholder while a grid loads. */
export const EventCardGridSkeleton: React.FC<{ count?: number }> = ({ count = 3 }) => (
    <Box sx={grid} aria-hidden>
        {Array.from({ length: count }, (_, i) => (
            <Card key={i} variant='outlined'>
                <Skeleton variant='rectangular' sx={{ aspectRatio: '16 / 9', height: 'auto' }} />
                <CardContent>
                    <Skeleton width='40%' />
                    <Skeleton width='90%' height={32} />
                    <Skeleton width='60%' />
                </CardContent>
            </Card>
        ))}
    </Box>
);
