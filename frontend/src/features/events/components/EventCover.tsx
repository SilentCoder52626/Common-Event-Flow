import { Box, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import React from 'react';
import { champagne, fonts, ivory, stub } from '@/theme/tokens';

interface EventCoverProps {
    url: string | null;
    /** Start instant (UTC) and zone: the placeholder prints the date as the event's own calendar has it. */
    startsAtUtc: string;
    timeZoneId: string;
    category: string;
    /** CSS aspect ratio, e.g. '16 / 10'. */
    ratio?: string | Record<string, string>;
    /** Load eagerly (the hero) instead of lazily (cards further down the page). */
    eager?: boolean;
    sx?: SxProps<Theme>;
}

const dateParts = (utc: string, zone: string): { day: string; month: string; weekday: string } => {
    const parts = new Intl.DateTimeFormat('en', {
        day: 'numeric',
        month: 'short',
        weekday: 'long',
        timeZone: zone,
    }).formatToParts(new Date(utc));
    const get = (type: Intl.DateTimeFormatPartTypes) =>
        parts.find((p) => p.type === type)?.value ?? '';
    return { day: get('day'), month: get('month'), weekday: get('weekday') };
};

/**
 * An event's cover image, or, when it has none, a printed-ticket placeholder: the day of the
 * month set large, with the month and category. Decorative either way (the same facts are in the
 * text beside it), so it is hidden from assistive tech and adds nothing to a link's name.
 */
export const EventCover: React.FC<EventCoverProps> = ({
    url,
    startsAtUtc,
    timeZoneId,
    category,
    ratio = '16 / 10',
    eager = false,
    sx,
}) => {
    const frame: SxProps<Theme> = {
        position: 'relative',
        width: '100%',
        aspectRatio: ratio,
        overflow: 'hidden',
        display: 'block',
    };
    if (url) {
        return (
            <Box sx={[frame, ...(Array.isArray(sx) ? sx : [sx])]}>
                <Box
                    component='img'
                    src={url}
                    alt=''
                    loading={eager ? 'eager' : 'lazy'}
                    decoding='async'
                    className='event-cover-media'
                    sx={{
                        position: 'absolute',
                        inset: 0,
                        width: '100%',
                        height: '100%',
                        objectFit: 'cover',
                    }}
                />
            </Box>
        );
    }
    const { day, month, weekday } = dateParts(startsAtUtc, timeZoneId);
    return (
        <Box
            aria-hidden
            sx={[
                frame,
                (theme) => ({
                    backgroundColor: stub.light,
                    ...theme.applyStyles('dark', { backgroundColor: stub.dark }),
                    color: ivory[100],
                    display: 'flex',
                    flexDirection: 'column',
                    justifyContent: 'space-between',
                    p: { xs: 2, sm: 2.5 },
                    // A faint perforation down the right, like a ticket's stub line.
                    backgroundImage: `linear-gradient(${champagne[500]} 50%, transparent 50%)`,
                    backgroundSize: '1px 8px',
                    backgroundRepeat: 'repeat-y',
                    backgroundPosition: '78% 0',
                }),
                ...(Array.isArray(sx) ? sx : [sx]),
            ]}
        >
            <Typography
                component='span'
                sx={{
                    fontSize: '0.8125rem',
                    fontWeight: 500,
                    color: champagne[300],
                    maxWidth: '70%',
                }}
                noWrap
            >
                {category}
            </Typography>
            <Box className='event-cover-media' sx={{ maxWidth: '72%' }}>
                <Typography
                    component='span'
                    sx={{
                        display: 'block',
                        fontFamily: fonts.serif,
                        fontSize: 'clamp(3rem, 2rem + 4vw, 4.5rem)',
                        lineHeight: 0.9,
                        letterSpacing: '-0.02em',
                    }}
                >
                    {day}
                </Typography>
                <Typography
                    component='span'
                    sx={{ display: 'block', fontSize: '0.875rem', mt: 1, opacity: 0.8 }}
                >
                    {month}, {weekday}
                </Typography>
            </Box>
        </Box>
    );
};

export default EventCover;
