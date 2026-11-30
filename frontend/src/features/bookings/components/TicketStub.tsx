import { Box, Chip, Stack, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import React from 'react';
import { formatEventTimeRange } from '~features/organizer/helpers/eventTime';
import { modeLabels } from '~features/organizer/helpers/eventLabels';
import { bookingStatusColors, bookingStatusLabels, placesLabel } from '../helpers/bookingLabels';
import type { BookingDetail } from '../types';

/** Notches cut into the perforation, in the page colour, so the stub reads as a tear-off ticket. */
const perforation: SxProps<Theme> = {
    position: 'relative',
    borderLeft: { md: '2px dashed' },
    borderTop: { xs: '2px dashed', md: 'none' },
    borderColor: 'divider',
    '&::before, &::after': {
        content: '""',
        position: 'absolute',
        width: 22,
        height: 22,
        borderRadius: '50%',
        bgcolor: 'background.default',
        border: 1,
        borderColor: 'divider',
    },
    '&::before': { top: { xs: -12, md: -12 }, left: { xs: -12, md: -12 } },
    '&::after': {
        bottom: { xs: 'auto', md: -12 },
        top: { xs: -12, md: 'auto' },
        left: { md: -12 },
        right: { xs: -12, md: 'auto' },
    },
};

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
                gridTemplateColumns: { xs: '1fr', md: '1fr 260px' },
                border: 1,
                borderColor: 'divider',
                borderRadius: 2,
                bgcolor: 'background.paper',
                overflow: 'hidden',
            }}
        >
            <Stack spacing={1.25} sx={{ p: { xs: 2.5, md: 3.5 } }}>
                <Chip
                    size='small'
                    label={bookingStatusLabels[booking.status]}
                    color={bookingStatusColors[booking.status]}
                    sx={{ alignSelf: 'flex-start', fontWeight: 600 }}
                />
                <Typography
                    variant='h1'
                    component='h1'
                    sx={{ fontSize: { xs: '1.75rem', md: '2.25rem' }, textWrap: 'balance' }}
                >
                    {event.title}
                </Typography>
                <Typography>
                    {formatEventTimeRange(event.startsAt.utc, event.endsAt.utc, event.timeZoneId)}
                </Typography>
                <Typography color='text.secondary'>{where}</Typography>
            </Stack>
            <Stack
                spacing={0.5}
                justifyContent='center'
                sx={{ ...perforation, p: { xs: 2.5, md: 3.5 }, bgcolor: 'action.hover' }}
            >
                <Typography variant='body2' color='text.secondary'>
                    Booking number
                </Typography>
                <Typography
                    sx={{
                        fontSize: '1.6rem',
                        fontWeight: 700,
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
