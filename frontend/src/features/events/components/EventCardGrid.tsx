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
import { EventCover } from './EventCover';

/** The whole card is one real link (middle-click, preloading and typed params work). */
const CardLink = createLink(
    React.forwardRef<HTMLAnchorElement, CardActionAreaProps<'a'>>((props, ref) => (
        <CardActionArea component='a' ref={ref} {...props} />
    )),
);

const grid = {
    display: 'grid',
    gap: { xs: 2, md: 3 },
    gridTemplateColumns: {
        xs: '1fr',
        sm: 'repeat(2, minmax(0, 1fr))',
        lg: 'repeat(3, minmax(0, 1fr))',
    },
    p: 0,
    m: 0,
    listStyle: 'none',
} as const;

const cardSx = {
    display: 'flex',
    transition: 'border-color 180ms, box-shadow 180ms',
    '&:hover': { borderColor: 'text.secondary', boxShadow: 3 },
    '& .event-cover-media': { transition: 'transform 400ms cubic-bezier(0.22, 1, 0.36, 1)' },
    '&:hover .event-cover-media': { transform: 'scale(1.03)' },
    '@media (prefers-reduced-motion: reduce)': {
        '&:hover .event-cover-media': { transform: 'none' },
    },
    // Keyboard focus outlines the whole card, not just the area inside its border.
    '&:has(a:focus-visible)': {
        outline: '2px solid',
        outlineColor: 'primary.main',
        outlineOffset: 2,
    },
} as const;

export const EventCardItem: React.FC<{ event: EventCard }> = ({ event }) => {
    const price = cardPrice(event);
    return (
        <Card component='li' sx={cardSx}>
            <CardLink
                to='/events/$slug'
                params={{ slug: event.slug }}
                sx={{
                    display: 'flex',
                    flexDirection: 'column',
                    alignItems: 'stretch',
                    '& .MuiCardActionArea-focusHighlight': { display: 'none' },
                    '&.Mui-focusVisible': { outline: 'none' },
                }}
            >
                <EventCover
                    url={event.coverImageUrl}
                    startsAtUtc={event.startsAt.utc}
                    timeZoneId={event.timeZoneId}
                    category={event.category.name}
                />
                <Stack spacing={0.75} sx={{ flex: 1, width: '100%', p: 2.5, pb: 2 }}>
                    <Typography variant='body2' color='secondary' sx={{ fontWeight: 600 }}>
                        {formatEventShort(event.startsAt.utc, event.timeZoneId)}
                    </Typography>
                    <Typography
                        variant='h6'
                        component='h3'
                        sx={{
                            fontSize: '1.0625rem',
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
                </Stack>
                {price || event.hasAvailability ? (
                    // Above the price, a dashed rule: the tear line of a ticket.
                    <Stack
                        direction='row'
                        spacing={1}
                        alignItems='center'
                        justifyContent='space-between'
                        flexWrap='wrap'
                        useFlexGap
                        sx={{
                            borderTop: '1px dashed',
                            borderColor: 'divider',
                            mx: 2.5,
                            py: 1.5,
                            rowGap: 0.75,
                        }}
                    >
                        {price ? (
                            <Typography
                                sx={{
                                    fontWeight: 600,
                                    fontSize: '0.9375rem',
                                    fontVariantNumeric: 'tabular-nums',
                                    // A price is never cut short: on a narrow card the chip
                                    // moves under it instead.
                                    whiteSpace: 'nowrap',
                                }}
                            >
                                {price}
                            </Typography>
                        ) : (
                            <span />
                        )}
                        {event.hasAvailability ? (
                            <Chip
                                size='small'
                                color='success'
                                variant='outlined'
                                label='Booking open'
                                sx={{ flexShrink: 0 }}
                            />
                        ) : null}
                    </Stack>
                ) : null}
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
            <Card key={i}>
                <Skeleton variant='rectangular' sx={{ aspectRatio: '16 / 10', height: 'auto' }} />
                <CardContent sx={{ p: 2.5 }}>
                    <Skeleton width='40%' />
                    <Skeleton width='90%' height={32} />
                    <Skeleton width='60%' />
                    <Skeleton width='35%' sx={{ mt: 2 }} />
                </CardContent>
            </Card>
        ))}
    </Box>
);
