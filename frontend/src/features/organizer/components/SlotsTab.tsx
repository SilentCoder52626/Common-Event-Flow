import AddOutlined from '@mui/icons-material/AddOutlined';
import ScheduleOutlined from '@mui/icons-material/ScheduleOutlined';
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
    TextField,
    Typography,
} from '@mui/material';
import { useMutation, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import React, { useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { catalogApi, catalogQueryKeys } from '~features/catalog/api/catalogApi';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { organizerEventKeys } from '../api/organizerEventsApi';
import { slotKeys, slotsApi } from '../api/slotsApi';
import { formatEventTimeRange } from '../helpers/eventTime';
import { formatMoney } from '../helpers/money';
import { SlotLimits, slotFromType, toSlotRequest } from '../helpers/slotForm';
import type { EventSlot, OrganizerEvent, SlotStatus } from '../types';
import { SlotFormDialog } from './SlotFormDialog';

const statusColor: Record<SlotStatus, 'success' | 'warning' | 'error'> = {
    Open: 'success',
    Closed: 'warning',
    Cancelled: 'error',
};

type SlotAction = { kind: 'close' | 'reopen'; slot: EventSlot };

const SlotCard: React.FC<{
    slot: EventSlot;
    event: OrganizerEvent;
    editable: boolean;
    busy: boolean;
    onEdit: () => void;
    onToggle: () => void;
    onCancel: () => void;
    onDelete: () => void;
}> = ({ slot, event, editable, busy, onEdit, onToggle, onCancel, onDelete }) => {
    const { reserved, confirmed, available } = slot.inventory;
    const taken = reserved + confirmed;
    const cancelled = slot.status === 'Cancelled';
    const where = [slot.room, slot.hostName].filter(Boolean).join(' · ');
    return (
        <Card
            variant='outlined'
            component='li'
            sx={{ listStyle: 'none', opacity: cancelled ? 0.75 : 1 }}
        >
            <CardContent>
                <Stack spacing={1.25}>
                    <Stack
                        direction='row'
                        spacing={1}
                        alignItems='center'
                        flexWrap='wrap'
                        useFlexGap
                    >
                        <Typography variant='h6' component='h3'>
                            {slot.name}
                        </Typography>
                        <Chip size='small' label={slot.status} color={statusColor[slot.status]} />
                        {slot.price !== null && slot.currencyCode ? (
                            <Typography sx={{ ml: 'auto', fontWeight: 600 }}>
                                {slot.price === 0
                                    ? 'Free'
                                    : formatMoney(slot.price, slot.currencyCode)}
                            </Typography>
                        ) : null}
                    </Stack>
                    <Typography variant='body2'>
                        {formatEventTimeRange(slot.startsAt.utc, slot.endsAt.utc, event.timeZoneId)}
                    </Typography>
                    {where ? (
                        <Typography variant='body2' color='text.secondary'>
                            {where}
                        </Typography>
                    ) : null}
                    {cancelled ? (
                        <Typography variant='body2' color='error'>
                            Cancelled: {slot.cancellationReason}
                        </Typography>
                    ) : (
                        <Stack spacing={0.5}>
                            <Typography variant='body2'>
                                {confirmed.toLocaleString()} booked · {reserved.toLocaleString()}{' '}
                                held · {(available ?? 0).toLocaleString()} left of{' '}
                                {slot.capacity.toLocaleString()}
                            </Typography>
                            <LinearProgress
                                variant='determinate'
                                value={Math.min(100, (taken / slot.capacity) * 100)}
                                aria-label={`${slot.name}: ${taken} of ${slot.capacity} places taken`}
                            />
                        </Stack>
                    )}
                    {editable && !cancelled ? (
                        <Stack direction='row' spacing={1} flexWrap='wrap' useFlexGap>
                            <Button size='small' onClick={onEdit}>
                                Edit
                            </Button>
                            <Button size='small' onClick={onToggle} disabled={busy}>
                                {slot.status === 'Open' ? 'Close' : 'Reopen'}
                            </Button>
                            {event.publishedAtUtc ? (
                                <Button size='small' color='error' onClick={onCancel}>
                                    Cancel slot
                                </Button>
                            ) : (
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

/** The event's time slots in schedule order, with live bookings and their actions. */
export const SlotsTab: React.FC<{ event: OrganizerEvent; readOnly: boolean }> = ({
    event,
    readOnly,
}) => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const { data: slots } = useSuspenseQuery({
        queryKey: slotKeys.list(event.id),
        queryFn: () => slotsApi.list(event.id),
    });
    const { data: currencies } = useSuspenseQuery({
        queryKey: catalogQueryKeys.currencies,
        queryFn: catalogApi.listCurrencies,
        staleTime: 30 * 60_000,
    });
    const [editing, setEditing] = useState<EventSlot | 'new' | null>(null);
    const [cancelling, setCancelling] = useState<EventSlot | null>(null);
    const [deleting, setDeleting] = useState<EventSlot | null>(null);
    const [reason, setReason] = useState('');

    const refresh = async (): Promise<void> => {
        await Promise.all([
            queryClient.invalidateQueries({ queryKey: slotKeys.list(event.id) }),
            queryClient.invalidateQueries({
                queryKey: organizerEventKeys.detail(event.id),
                exact: true,
            }),
        ]);
    };
    const priced = event.bookingModel === 'SlotsOnly';

    const toggle = useMutation({
        mutationFn: ({ kind, slot }: SlotAction) =>
            kind === 'close'
                ? slotsApi.close(event.id, slot.id)
                : // Reopening is an edit of the status, so it carries the slot's version.
                  slotsApi.update(
                      event.id,
                      slot.id,
                      { ...toSlotRequest(slotFromType(slot), priced), status: 'Open' },
                      slot.version,
                  ),
        onSuccess: async (saved, { kind }) => {
            await refresh();
            showSuccess(
                kind === 'close'
                    ? `“${saved.name}” closed to new bookings.`
                    : `“${saved.name}” reopened.`,
            );
        },
    });
    const cancel = useMutation({
        mutationFn: ({ slot, why }: { slot: EventSlot; why: string }) =>
            slotsApi.cancel(event.id, slot.id, why),
        onSuccess: async (saved) => {
            await refresh();
            setCancelling(null);
            setReason('');
            showSuccess(`“${saved.name}” cancelled.`);
        },
    });
    const remove = useMutation({
        mutationFn: (slot: EventSlot) => slotsApi.remove(event.id, slot.id),
        onSuccess: async (_, slot) => {
            await refresh();
            setDeleting(null);
            showSuccess(`“${slot.name}” deleted.`);
        },
    });

    if (event.bookingModel === 'TicketsOnly') {
        return (
            <Alert severity='info' role='note'>
                This event is booked by ticket only, so it has no time slots.
                {event.publishedAtUtc
                    ? ''
                    : ' To offer sessions, change how attendees book on the Details tab.'}
            </Alert>
        );
    }

    const editingSlot = editing === 'new' ? null : editing;
    const eventCurrency =
        slots.find((s) => s.id !== editingSlot?.id && s.currencyCode)?.currencyCode ?? null;
    const shared = event.slotCapacityPolicy === 'SharedEventCapacity';
    const places = slots
        .filter((s) => s.status !== 'Cancelled')
        .reduce((sum, s) => sum + s.capacity, 0);
    const reasonLength = reason.trim().length;
    const reasonError = cancel.error
        ? toApiError(cancel.error).fieldErrors.reason?.join(' ')
        : undefined;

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
                    {!shared
                        ? 'Each slot has its own places (independent sessions).'
                        : event.capacity === null
                          ? `${places.toLocaleString()} places across slots · no overall event limit`
                          : `Slots share the event’s places: ${places.toLocaleString()} of ${event.capacity.toLocaleString()} used`}
                </Typography>
                {readOnly ? null : (
                    <Button
                        variant='contained'
                        startIcon={<AddOutlined />}
                        onClick={() => setEditing('new')}
                    >
                        Add time slot
                    </Button>
                )}
            </Stack>
            <ApiErrorAlert error={toggle.error} />

            {slots.length === 0 ? (
                <Stack spacing={1.5} alignItems='center' sx={{ py: 4, textAlign: 'center' }}>
                    <ScheduleOutlined sx={{ fontSize: 44, color: 'text.secondary' }} aria-hidden />
                    <Typography variant='h6' component='h3'>
                        No time slots yet
                    </Typography>
                    <Typography color='text.secondary' sx={{ maxWidth: 440 }}>
                        Add the sessions or appointment times attendees can choose, e.g. “Workshop
                        A, 10:00–12:00”.
                    </Typography>
                </Stack>
            ) : (
                <Stack component='ul' spacing={1.5} sx={{ p: 0, m: 0 }} aria-label='Time slots'>
                    {slots.map((s) => (
                        <SlotCard
                            key={s.id}
                            slot={s}
                            event={event}
                            editable={!readOnly}
                            busy={toggle.isPending}
                            onEdit={() => setEditing(s)}
                            onToggle={() =>
                                toggle.mutate({
                                    kind: s.status === 'Open' ? 'close' : 'reopen',
                                    slot: s,
                                })
                            }
                            onCancel={() => {
                                cancel.reset();
                                setReason('');
                                setCancelling(s);
                            }}
                            onDelete={() => {
                                remove.reset();
                                setDeleting(s);
                            }}
                        />
                    ))}
                </Stack>
            )}

            {editing !== null ? (
                <SlotFormDialog
                    key={editingSlot?.id ?? 'new'}
                    event={event}
                    slot={
                        editingSlot
                            ? (slots.find((s) => s.id === editingSlot.id) ?? editingSlot)
                            : null
                    }
                    currencies={currencies}
                    eventCurrency={eventCurrency}
                    onClose={() => setEditing(null)}
                />
            ) : null}

            <Dialog
                open={cancelling !== null}
                onClose={() => setCancelling(null)}
                fullWidth
                maxWidth='sm'
                aria-labelledby='cancel-slot-title'
            >
                <DialogTitle id='cancel-slot-title'>Cancel “{cancelling?.name}”?</DialogTitle>
                <DialogContent>
                    <Stack spacing={2} sx={{ pt: 1 }}>
                        <DialogContentText>
                            This cannot be undone. The slot stops taking bookings and attendees will
                            see your reason. To pause bookings instead, close the slot.
                        </DialogContentText>
                        <TextField
                            label='Reason for attendees'
                            required
                            multiline
                            minRows={3}
                            value={reason}
                            onChange={(e) => setReason(e.target.value)}
                            error={!!reasonError}
                            helperText={
                                reasonError ??
                                `${reasonLength}/${SlotLimits.reasonMax} characters, at least ${SlotLimits.reasonMin}.`
                            }
                            slotProps={{ htmlInput: { maxLength: SlotLimits.reasonMax } }}
                        />
                        {reasonError ? null : <ApiErrorAlert error={cancel.error} />}
                    </Stack>
                </DialogContent>
                <DialogActions>
                    <Button onClick={() => setCancelling(null)}>Keep the slot</Button>
                    <Button
                        color='error'
                        variant='contained'
                        disabled={reasonLength < SlotLimits.reasonMin || cancel.isPending}
                        onClick={() =>
                            cancelling && cancel.mutate({ slot: cancelling, why: reason.trim() })
                        }
                    >
                        Cancel slot
                    </Button>
                </DialogActions>
            </Dialog>

            <Dialog
                open={deleting !== null}
                onClose={() => setDeleting(null)}
                aria-labelledby='delete-slot-title'
            >
                <DialogTitle id='delete-slot-title'>Delete “{deleting?.name}”?</DialogTitle>
                <DialogContent>
                    <DialogContentText>
                        The event has never been published, so nobody has booked this slot. This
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

export default SlotsTab;
