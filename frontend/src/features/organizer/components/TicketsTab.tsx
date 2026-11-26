import AddOutlined from '@mui/icons-material/AddOutlined';
import ConfirmationNumberOutlined from '@mui/icons-material/ConfirmationNumberOutlined';
import {
    Alert,
    Button,
    Card,
    CardContent,
    Chip,
    Dialog,
    DialogActions,
    DialogContent,
    DialogContentText,
    DialogTitle,
    LinearProgress,
    Stack,
    Typography,
} from '@mui/material';
import { useMutation, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import React, { useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { catalogApi, catalogQueryKeys } from '~features/catalog/api/catalogApi';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { organizerEventKeys } from '../api/organizerEventsApi';
import { ticketKeys, ticketsApi } from '../api/ticketsApi';
import { formatEventDateTime } from '../helpers/eventTime';
import { formatMoney } from '../helpers/money';
import { ticketStatusOptions } from '../helpers/ticketForm';
import type { OrganizerEvent, TicketStatus, TicketType } from '../types';
import { TicketFormDialog } from './TicketFormDialog';

const statusChip: Record<TicketStatus, { color: 'success' | 'warning' | 'default' | 'info' }> = {
    Active: { color: 'success' },
    Paused: { color: 'warning' },
    Hidden: { color: 'info' },
    Inactive: { color: 'default' },
};

const priceText = (t: TicketType): string =>
    t.isComplimentary ? 'Complimentary' : t.isFree ? 'Free' : formatMoney(t.price, t.currencyCode);

const saleWindowText = (t: TicketType, zone: string): string | null => {
    const from = t.salesStartAt ? formatEventDateTime(t.salesStartAt.utc, zone) : null;
    const until = t.salesEndAt ? formatEventDateTime(t.salesEndAt.utc, zone) : null;
    if (from && until) return `On sale ${from} – ${until}`;
    if (from) return `On sale from ${from}`;
    if (until) return `On sale until ${until}`;
    return null;
};

const TicketCard: React.FC<{
    ticket: TicketType;
    event: OrganizerEvent;
    editable: boolean;
    onEdit: () => void;
    onDelete: () => void;
}> = ({ ticket, event, editable, onEdit, onDelete }) => {
    const { reserved, confirmed, available } = ticket.inventory;
    const taken = reserved + confirmed;
    const window = saleWindowText(ticket, event.timeZoneId);
    const status = ticketStatusOptions.find((o) => o.value === ticket.status);
    return (
        <Card variant='outlined' component='li' sx={{ listStyle: 'none' }}>
            <CardContent>
                <Stack spacing={1.5}>
                    <Stack
                        direction='row'
                        spacing={1}
                        alignItems='center'
                        flexWrap='wrap'
                        useFlexGap
                    >
                        <Typography variant='h6' component='h3'>
                            {ticket.name}
                        </Typography>
                        <Chip
                            size='small'
                            label={status?.label}
                            color={statusChip[ticket.status].color}
                        />
                        <Typography sx={{ ml: 'auto', fontWeight: 600 }}>
                            {priceText(ticket)}
                        </Typography>
                    </Stack>
                    {ticket.description ? (
                        <Typography variant='body2' color='text.secondary'>
                            {ticket.description}
                        </Typography>
                    ) : null}
                    <Stack spacing={0.5}>
                        <Typography variant='body2'>
                            {confirmed.toLocaleString()} sold · {reserved.toLocaleString()} held ·{' '}
                            {(available ?? 0).toLocaleString()} left of{' '}
                            {ticket.allocatedQuantity.toLocaleString()}
                        </Typography>
                        <LinearProgress
                            variant='determinate'
                            value={Math.min(100, (taken / ticket.allocatedQuantity) * 100)}
                            aria-label={`${ticket.name}: ${taken} of ${ticket.allocatedQuantity} places taken`}
                        />
                    </Stack>
                    <Typography variant='body2' color='text.secondary'>
                        {ticket.minPerOrder === ticket.maxPerOrder
                            ? `${ticket.minPerOrder} per order`
                            : `${ticket.minPerOrder}–${ticket.maxPerOrder} per order`}
                        {window ? ` · ${window}` : ''}
                    </Typography>
                    {editable ? (
                        <Stack direction='row' spacing={1}>
                            <Button size='small' onClick={onEdit}>
                                Edit
                            </Button>
                            {event.publishedAtUtc ? null : (
                                <Button size='small' color='error' onClick={onDelete}>
                                    Delete
                                </Button>
                            )}
                        </Stack>
                    ) : null}
                </Stack>
            </CardContent>
        </Card>
    );
};

/** The event's ticket types with live sales, and adding, editing and removing them. */
export const TicketsTab: React.FC<{ event: OrganizerEvent; readOnly: boolean }> = ({
    event,
    readOnly,
}) => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const { data: tickets } = useSuspenseQuery({
        queryKey: ticketKeys.list(event.id),
        queryFn: () => ticketsApi.list(event.id),
    });
    const { data: currencies } = useSuspenseQuery({
        queryKey: catalogQueryKeys.currencies,
        queryFn: catalogApi.listCurrencies,
        staleTime: 30 * 60_000,
    });
    const [editing, setEditing] = useState<TicketType | 'new' | null>(null);
    const [deleting, setDeleting] = useState<TicketType | null>(null);

    const remove = useMutation({
        mutationFn: (t: TicketType) => ticketsApi.remove(event.id, t.id),
        onSuccess: async (_, t) => {
            await Promise.all([
                queryClient.invalidateQueries({ queryKey: ticketKeys.list(event.id) }),
                queryClient.invalidateQueries({
                    queryKey: organizerEventKeys.detail(event.id),
                    exact: true,
                }),
            ]);
            setDeleting(null);
            showSuccess(`“${t.name}” deleted.`);
        },
    });

    if (event.bookingModel === 'SlotsOnly') {
        return (
            <Alert severity='info' role='note'>
                This event is booked by time slot, so it has no tickets.
                {event.publishedAtUtc
                    ? ''
                    : ' To sell tickets, change how attendees book on the Details tab.'}
            </Alert>
        );
    }

    // Every ticket of an event shares one currency; a new one must use it too.
    const editingTicket = editing === 'new' ? null : editing;
    const others = tickets.filter((t) => t.id !== editingTicket?.id);
    const eventCurrency = others[0]?.currencyCode ?? null;
    const allocated = tickets
        .filter((t) => t.status !== 'Inactive')
        .reduce((sum, t) => sum + t.allocatedQuantity, 0);

    return (
        <Stack spacing={2.5}>
            <Stack
                direction='row'
                justifyContent='space-between'
                alignItems='center'
                flexWrap='wrap'
                useFlexGap
                spacing={1}
            >
                <Typography color='text.secondary'>
                    {event.capacity === null
                        ? `${allocated.toLocaleString()} tickets allocated · no overall event limit`
                        : `${allocated.toLocaleString()} of ${event.capacity.toLocaleString()} event places allocated to tickets`}
                </Typography>
                {readOnly ? null : (
                    <Button
                        variant='contained'
                        startIcon={<AddOutlined />}
                        onClick={() => setEditing('new')}
                    >
                        Add ticket type
                    </Button>
                )}
            </Stack>

            {tickets.length === 0 ? (
                <Stack spacing={1.5} alignItems='center' sx={{ py: 4, textAlign: 'center' }}>
                    <ConfirmationNumberOutlined
                        sx={{ fontSize: 44, color: 'text.secondary' }}
                        aria-hidden
                    />
                    <Typography variant='h6' component='h3'>
                        No ticket types yet
                    </Typography>
                    <Typography color='text.secondary' sx={{ maxWidth: 440 }}>
                        Add at least one, e.g. “General” or “Early Bird”. A price of 0 makes a free
                        ticket.
                    </Typography>
                </Stack>
            ) : (
                <Stack component='ul' spacing={1.5} sx={{ p: 0, m: 0 }} aria-label='Ticket types'>
                    {tickets.map((t) => (
                        <TicketCard
                            key={t.id}
                            ticket={t}
                            event={event}
                            editable={!readOnly}
                            onEdit={() => setEditing(t)}
                            onDelete={() => {
                                remove.reset();
                                setDeleting(t);
                            }}
                        />
                    ))}
                </Stack>
            )}

            {editing !== null ? (
                <TicketFormDialog
                    // A fresh form per ticket; a newer version (after "Load latest") resets it in place.
                    key={editingTicket?.id ?? 'new'}
                    event={event}
                    ticket={
                        editingTicket
                            ? (tickets.find((t) => t.id === editingTicket.id) ?? editingTicket)
                            : null
                    }
                    currencies={currencies}
                    eventCurrency={eventCurrency}
                    onClose={() => setEditing(null)}
                />
            ) : null}

            <Dialog
                open={deleting !== null}
                onClose={() => setDeleting(null)}
                aria-labelledby='delete-ticket-title'
            >
                <DialogTitle id='delete-ticket-title'>Delete “{deleting?.name}”?</DialogTitle>
                <DialogContent>
                    <DialogContentText>
                        The event has never been published, so nobody has booked this ticket. This
                        cannot be undone.
                    </DialogContentText>
                    <ApiErrorAlert error={remove.error} />
                </DialogContent>
                <DialogActions>
                    <Button onClick={() => setDeleting(null)}>Keep it</Button>
                    <Button
                        color='error'
                        variant='contained'
                        disabled={remove.isPending}
                        onClick={() => deleting && remove.mutate(deleting)}
                    >
                        Delete
                    </Button>
                </DialogActions>
            </Dialog>
        </Stack>
    );
};

export default TicketsTab;
