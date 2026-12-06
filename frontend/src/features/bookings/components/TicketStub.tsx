import { Box, Chip, Stack, Typography } from '@mui/material';
import React from 'react';
import { stub } from '@/theme/tokens';
import { formatEventTimeRange } from '~features/organizer/helpers/eventTime';
import { modeLabels } from '~features/organizer/helpers/eventLabels';
import { bookingStatusColors, bookingStatusLabels, placesLabel } from '../helpers/bookingLabels';
import type { BookingDetail } from '../types';

/**
 * Notches cut into the perforation, in the page colour, so the stub reads as a tear-off ticket.
 * The stub is printed dark, so the notch colour comes from the page (captured above it), not from
 * the stub's own dark palette.
 */
const perforation = {
    position: 'relative',
    '&::before, &::after': {
        content: '""',
        position: 'absolute',
        width: 24,
        height: 24,
        borderRadius: '50%',
        bgcolor: 'var(--ef-page-bg)',
    },
    '&::before': { top: -12, left: { xs: -12, md: -12 } },
    '&::after': {
        bottom: { xs: 'auto', md: -12 },
        top: { xs: -12, md: 'auto' },
        left: { md: -12 },
        right: { xs: -12, md: 'auto' },
    },
} as const;

/** The booking at a glance, laid out like the ticket it stands for: the event on the left, the number to quote on the stub. */
export const TicketStub: React.FC<{ detail: BookingDetail }> = ({ detail }) => {
    const { booking, event } = detail;
    const places = booking.items.reduce((sum, i) => sum + i.quantity, 0);
    const where =
        event.mode === 'Online'
            ? 'Online'
            : event.venue?.venueName
              ? `${event.venue.venueName}, ${event.venue.city}`
              : modeLabels[event.mode];
    return (
        <Box
            component='section'
            aria-label='Your ticket'
            sx={{
                display: 'grid',
                '--ef-page-bg': 'var(--mui-palette-background-default)',
                gridTemplateColumns: { xs: '1fr', md: '1fr 280px' },
                border: 1,
                borderColor: 'divider',
                borderRadius: 3.5,
                bgcolor: 'background.paper',
                overflow: 'hidden',
                boxShadow: 2,
            }}
        >
            <Stack spacing={1.25} sx={{ p: { xs: 2.5, md: 4 } }}>
                <Chip
                    size='small'
                    label={bookingStatusLabels[booking.status]}
                    color={bookingStatusColors[booking.status]}
                    sx={{ alignSelf: 'flex-start', fontWeight: 600 }}
                />
                <Typography
                    variant='h1'
                    component='h1'
                    sx={{
                        fontSize: { xs: '2rem', md: '2.75rem' },
                        textWrap: 'balance',
                        overflowWrap: 'anywhere',
                    }}
                >
                    {event.title}
                </Typography>
                <Typography>
                    {formatEventTimeRange(event.startsAt.utc, event.endsAt.utc, event.timeZoneId)}
                </Typography>
                <Typography color='text.secondary'>{where}</Typography>
            </Stack>
            <Stack
                className='dark'
                spacing={0.5}
                justifyContent='center'
                sx={(theme) => ({
                    ...perforation,
                    p: { xs: 2.5, md: 4 },
                    // Ink on light pages, warm foil on dark ones (see tokens.stub).
                    backgroundColor: stub.light,
                    color: 'text.primary',
                    ...theme.applyStyles('dark', { backgroundColor: stub.dark }),
                })}
            >
                <Typography variant='body2' color='text.secondary'>
                    Booking number
                </Typography>
                <Typography
                    sx={{
                        fontSize: { xs: '1.5rem', md: '1.375rem' },
                        fontWeight: 700,
                        whiteSpace: 'nowrap', // a code people read out is never split
                        color: 'primary.main',
                        letterSpacing: '0.06em',
                        fontVariantNumeric: 'tabular-nums',
                        lineHeight: 1.2,
                    }}
                >
                    {booking.bookingNumber}
                </Typography>
                <Typography variant='body2' color='text.secondary'>
                    {placesLabel(places)}
                </Typography>
            </Stack>
        </Box>
    );
};

export default TicketStub;
