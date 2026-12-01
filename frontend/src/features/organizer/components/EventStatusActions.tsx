import {
    Alert,
    AlertTitle,
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogContentText,
    DialogTitle,
    Stack,
    TextField,
    Tooltip,
} from '@mui/material';
import { useMutation } from '@tanstack/react-query';
import React, { useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { organizerEventsApi } from '../api/organizerEventsApi';
import { useEventCache } from '../hooks/useEventCache';
import type { OrganizerEvent } from '../types';

const REASON_MIN = 10;
const REASON_MAX = 500;

type Action = 'publish' | 'unpublish' | 'cancel' | 'complete';

const successMessages: Record<Action, string> = {
    publish: 'Published. Your event is now public.',
    unpublish: 'Unpublished. The event is hidden; existing bookings stay valid.',
    cancel: 'Event cancelled.',
    complete: 'Event marked as completed.',
};

/** Publish / unpublish / cancel / complete, offered as the server's `nextStatuses` allow. */
export const EventStatusActions: React.FC<{ event: OrganizerEvent }> = ({ event }) => {
    const cacheEvent = useEventCache();
    const { showSuccess } = useMuiSnackbar();
    const [confirm, setConfirm] = useState<'unpublish' | 'cancel' | null>(null);
    const [reason, setReason] = useState('');

    const change = useMutation({
        mutationFn: ({ action, why }: { action: Action; why?: string }) => {
            switch (action) {
                case 'publish':
                    return organizerEventsApi.publish(event.id);
                case 'unpublish':
                    return organizerEventsApi.unpublish(event.id);
                case 'cancel':
                    return organizerEventsApi.cancel(event.id, why ?? '');
                case 'complete':
                    return organizerEventsApi.complete(event.id);
            }
        },
        onSuccess: async (updated, { action }) => {
            await cacheEvent(updated);
            setConfirm(null);
            setReason('');
            showSuccess(successMessages[action]);
        },
    });

    const can = (status: OrganizerEvent['status']): boolean => event.nextStatuses.includes(status);
    // Read the clock once per mount, not on every render.
    const [openedAt] = useState(() => Date.now());
    const ended = openedAt >= Date.parse(event.endsAt.utc);
    const error = change.error ? toApiError(change.error) : null;
    const blockers =
        error?.code === 'EVENT_NOT_PUBLISHABLE' ? (error.fieldErrors.publish ?? []) : [];
    const reasonError = confirm === 'cancel' ? error?.fieldErrors.reason?.join(' ') : undefined;
    const reasonLength = reason.trim().length;

    if (event.nextStatuses.length === 0) {
        return null;
    }

    return (
        <Stack spacing={2}>
            <Stack direction='row' spacing={1.5} flexWrap='wrap' useFlexGap>
                {can('Published') ? (
                    <Button
                        variant='contained'
                        disabled={change.isPending}
                        onClick={() => change.mutate({ action: 'publish' })}
                    >
                        {event.status === 'Unpublished' ? 'Publish again' : 'Publish'}
                    </Button>
                ) : null}
                {can('Unpublished') ? (
                    <Button
                        variant='outlined'
                        disabled={change.isPending}
                        onClick={() => setConfirm('unpublish')}
                    >
                        Unpublish
                    </Button>
                ) : null}
                {can('Completed') ? (
                    <Tooltip title={ended ? '' : 'Available once the event has ended.'}>
                        <span>
                            <Button
                                variant='outlined'
                                disabled={!ended || change.isPending}
                                onClick={() => change.mutate({ action: 'complete' })}
                            >
                                Mark as completed
                            </Button>
                        </span>
                    </Tooltip>
                ) : null}
                {can('Cancelled') ? (
                    <Button
                        color='error'
                        disabled={change.isPending}
                        onClick={() => {
                            change.reset();
                            setConfirm('cancel');
                        }}
                    >
                        Cancel event
                    </Button>
                ) : null}
            </Stack>

            {blockers.length > 0 ? (
                <Alert severity='warning' role='alert'>
                    <AlertTitle>The event cannot be published yet</AlertTitle>
                    <ul style={{ margin: 0, paddingLeft: 20 }}>
                        {blockers.map((b) => (
                            <li key={b}>{b}</li>
                        ))}
                    </ul>
                </Alert>
            ) : confirm === null ? (
                <ApiErrorAlert error={change.error} />
            ) : null}

            <Dialog
                open={confirm === 'unpublish'}
                onClose={() => setConfirm(null)}
                aria-labelledby='unpublish-title'
            >
                <DialogTitle id='unpublish-title'>Unpublish this event?</DialogTitle>
                <DialogContent>
                    <DialogContentText>
                        It disappears from public listings and stops taking new bookings. Existing
                        bookings stay valid, and you can publish it again later.
                    </DialogContentText>
                    <ApiErrorAlert error={change.error} />
                </DialogContent>
                <DialogActions>
                    <Button onClick={() => setConfirm(null)}>Keep it public</Button>
                    <Button
                        variant='contained'
                        disabled={change.isPending}
                        onClick={() => change.mutate({ action: 'unpublish' })}
                    >
                        Unpublish
                    </Button>
                </DialogActions>
            </Dialog>

            <Dialog
                open={confirm === 'cancel'}
                onClose={() => setConfirm(null)}
                fullWidth
                maxWidth='sm'
                aria-labelledby='cancel-title'
            >
                <DialogTitle id='cancel-title'>Cancel this event?</DialogTitle>
                <DialogContent>
                    <Stack spacing={2} sx={{ pt: 1 }}>
                        <DialogContentText>
                            This cannot be undone. The event stops taking bookings at once. Then
                            every booking is cancelled and its tickets stop working, and anything
                            paid is refunded in full, whatever the event's refund policy.
                        </DialogContentText>
                        <DialogContentText>
                            Everyone with a booking is emailed with your reason, and gets a second
                            email when their refund is done.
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
                                `${reasonLength}/${REASON_MAX} characters, at least ${REASON_MIN}.`
                            }
                            slotProps={{ htmlInput: { maxLength: REASON_MAX } }}
                        />
                        {reasonError ? null : <ApiErrorAlert error={change.error} />}
                    </Stack>
                </DialogContent>
                <DialogActions>
                    <Button onClick={() => setConfirm(null)}>Keep the event</Button>
                    <Button
                        color='error'
                        variant='contained'
                        disabled={reasonLength < REASON_MIN || change.isPending}
                        onClick={() => change.mutate({ action: 'cancel', why: reason.trim() })}
                    >
                        Cancel event
                    </Button>
                </DialogActions>
            </Dialog>
        </Stack>
    );
};

export default EventStatusActions;
