import { Box, Chip, Link as MuiLink, Stack, Typography } from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { createLink } from '@tanstack/react-router';
import React from 'react';
import { ticketKeys, ticketsApi } from '../api/ticketsApi';

const RouterLink = createLink(MuiLink);

/** A confirmed booking's tickets, one per attendee, each opening the ticket to show at the door. */
export const BookingTickets: React.FC<{ bookingId: string; bookingStatus: string }> = ({
    bookingId,
    bookingStatus,
}) => {
    const { data: tickets } = useSuspenseQuery({
        // Keyed on the status: confirming or cancelling the booking changes the tickets.
        queryKey: [...ticketKeys.forBooking(bookingId), bookingStatus],
        queryFn: () => ticketsApi.listForBooking(bookingId),
    });

    if (tickets.length === 0) {
        return null;
    }
    return (
        <Box
            component='ol'
            sx={{ m: 0, p: 0, listStyle: 'none', display: 'grid', gap: 1.5 }}
            aria-label='Tickets'
        >
            {tickets.map((t) => (
                <Box
                    component='li'
                    key={t.id}
                    sx={{
                        display: 'flex',
                        flexWrap: 'wrap',
                        alignItems: 'center',
                        justifyContent: 'space-between',
                        gap: 1.5,
                        p: 2,
                        border: 1,
                        borderColor: 'divider',
                        borderRadius: 1.5,
                        borderLeft: '3px solid',
                        borderLeftColor: t.status === 'Valid' ? 'secondary.main' : 'divider',
                    }}
                >
                    <Stack spacing={0.25} sx={{ minWidth: 0 }}>
                        <Typography sx={{ fontWeight: 600 }}>{t.attendeeName}</Typography>
                        <Typography variant='body2' color='text.secondary'>
                            {t.admission}, ticket{' '}
                            <Box component='span' sx={{ fontVariantNumeric: 'tabular-nums' }}>
                                {t.code}
                            </Box>
                        </Typography>
                    </Stack>
                    {t.status === 'Valid' ? (
                        <RouterLink
                            to='/tickets/$code'
                            params={{ code: t.code }}
                            sx={{ fontWeight: 600 }}
                            aria-label={`Show ticket ${t.code} for ${t.attendeeName}`}
                        >
                            Show ticket
                        </RouterLink>
                    ) : (
                        <Chip size='small' label='Cancelled' />
                    )}
                </Box>
            ))}
        </Box>
    );
};

export default BookingTickets;
