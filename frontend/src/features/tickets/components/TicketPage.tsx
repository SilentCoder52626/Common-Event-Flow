import { Alert, Box, Button, Stack, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { BackLink } from '~components/BackLink/BackLink';
import React from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { formatEventDateTime, formatEventTimeRange } from '~features/organizer/helpers/eventTime';
import { modeLabels } from '~features/organizer/helpers/eventLabels';
import { ticketKeys, ticketsApi } from '../api/ticketsApi';
import type { TicketDetail } from '../types';

const styles: Record<string, SxProps<Theme>> = {
    ticket: {
        display: 'grid',
        gridTemplateColumns: { xs: '1fr', md: '1fr 340px' },
        '--ef-page-bg': 'var(--mui-palette-background-default)',
        border: 1,
        borderColor: 'divider',
        borderRadius: 3.5,
        bgcolor: 'background.paper',
        boxShadow: 2,
        overflow: 'hidden',
        maxWidth: 920,
        '@media print': { gridTemplateColumns: '1fr 300px', breakInside: 'avoid' },
    },
    // The stub: on a phone it comes first, since it is what the door scans.
    stub: {
        order: { xs: -1, md: 0 },
        position: 'relative',
        borderLeft: { md: '2px dashed' },
        borderBottom: { xs: '2px dashed', md: 'none' },
        borderColor: 'divider',
        p: { xs: 3, md: 3.5 },
        alignItems: 'center',
        bgcolor: 'action.hover',
        // Notches where the stub tears off, in the page colour.
        '&::before, &::after': {
            content: '""',
            position: 'absolute',
            width: 24,
            height: 24,
            borderRadius: '50%',
            bgcolor: 'var(--ef-page-bg)',
            displayPrint: 'none',
        },
        '&::before': {
            left: { xs: -12, md: -12 },
            bottom: { xs: -12, md: 'auto' },
            top: { md: -12 },
        },
        '&::after': {
            right: { xs: -12, md: 'auto' },
            left: { md: -12 },
            bottom: -12,
        },
        '@media print': {
            order: 0,
            borderLeft: '2px dashed',
            borderBottom: 'none',
            bgcolor: 'transparent',
        },
    },
    // QR codes need dark on light, whatever the colour mode, and crisp module edges.
    qr: {
        width: 'min(280px, 72vw)',
        aspectRatio: '1',
        bgcolor: '#fff',
        borderRadius: 1,
        imageRendering: 'pixelated',
        display: 'block',
    },
    code: {
        fontSize: '1.5rem',
        fontWeight: 700,
        letterSpacing: '0.06em',
        fontVariantNumeric: 'tabular-nums',
        lineHeight: 1.2,
    },
};

const Detail: React.FC<{ label: string; children: React.ReactNode }> = ({ label, children }) => (
    <Box>
        <Typography variant='body2' color='text.secondary'>
            {label}
        </Typography>
        <Typography>{children}</Typography>
    </Box>
);

const where = (e: TicketDetail['event']): string => {
    const place = [e.venueName, e.addressLine, e.city].filter(Boolean).join(', ');
    if (e.mode === 'Online') return 'Online';
    return place || modeLabels[e.mode];
};

const TicketView: React.FC<{ code: string }> = ({ code }) => {
    const { data } = useSuspenseQuery({
        queryKey: ticketKeys.detail(code),
        queryFn: () => ticketsApi.get(code),
        // The QR code admits its holder; don't keep it around longer than the page.
        gcTime: 0,
    });
    const { ticket, event } = data;
    const valid = ticket.status === 'Valid' && data.qrCode !== null;

    return (
        <Stack spacing={3}>
            <BackLink to='/bookings/$bookingId' params={{ bookingId: data.bookingId }} search={{}}>
                Booking {data.bookingNumber}
            </BackLink>

            {valid ? null : (
                <Alert severity='warning' role='status'>
                    This ticket was cancelled
                    {ticket.voidedAtUtc
                        ? ` on ${formatEventDateTime(ticket.voidedAtUtc, event.timeZoneId)}`
                        : ''}{' '}
                    and no longer admits anyone.
                </Alert>
            )}

            <Box component='article' aria-label={`Ticket ${ticket.code}`} sx={styles.ticket}>
                <Stack spacing={2.5} sx={{ p: { xs: 3, md: 4 } }}>
                    <Typography
                        variant='h1'
                        sx={{
                            fontSize: { xs: '2rem', md: '2.75rem' },
                            textWrap: 'balance',
                            overflowWrap: 'anywhere',
                        }}
                    >
                        {event.title}
                    </Typography>
                    <Stack spacing={0.5}>
                        <Typography sx={{ fontWeight: 600 }}>
                            {formatEventTimeRange(
                                event.startsAt.utc,
                                event.endsAt.utc,
                                event.timeZoneId,
                            )}
                        </Typography>
                        <Typography color='text.secondary'>{where(event)}</Typography>
                    </Stack>
                    <Box
                        sx={{
                            display: 'grid',
                            gap: 2,
                            gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' },
                        }}
                    >
                        <Detail label='Attendee'>{ticket.attendeeName}</Detail>
                        <Detail label='Admits'>{ticket.admission}</Detail>
                        <Detail label='Booking'>{data.bookingNumber}</Detail>
                    </Box>
                </Stack>

                <Stack spacing={1.5} sx={styles.stub}>
                    {valid && data.qrCode ? (
                        <Box
                            component='img'
                            src={data.qrCode}
                            alt={`QR code for ticket ${ticket.code}`}
                            sx={styles.qr}
                        />
                    ) : null}
                    <Box sx={{ textAlign: 'center' }}>
                        <Typography variant='body2' color='text.secondary'>
                            Ticket code
                        </Typography>
                        <Typography sx={styles.code}>{ticket.code}</Typography>
                    </Box>
                </Stack>
            </Box>

            {valid && data.qrCode ? (
                <Stack spacing={1.5} sx={{ displayPrint: 'none' }}>
                    <Typography color='text.secondary' sx={{ maxWidth: '65ch' }}>
                        Show the QR code at the entrance, with your screen brightness up. If it will
                        not scan, the staff can look the ticket up by its code.
                    </Typography>
                    <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
                        <Button
                            variant='contained'
                            component='a'
                            href={data.qrCode}
                            download={`ticket-${ticket.code}.png`}
                        >
                            Download QR code
                        </Button>
                        <Button variant='outlined' onClick={() => window.print()}>
                            Print ticket
                        </Button>
                    </Stack>
                </Stack>
            ) : null}
        </Stack>
    );
};

/** One ticket to show at the door (FR-CHK-04): the event, who it admits, and its QR code. */
export const TicketPage: React.FC<{ code: string }> = ({ code }) => (
    <QueryErrorBoundary fallbackTitle='Could not load this ticket.'>
        <SuspenseLoader minHeight={420} label='Loading ticket'>
            <TicketView code={code} />
        </SuspenseLoader>
    </QueryErrorBoundary>
);

export default TicketPage;
