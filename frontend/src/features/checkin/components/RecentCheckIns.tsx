import {
    Box,
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogContentText,
    DialogTitle,
    Stack,
    TextField,
    Typography,
} from '@mui/material';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import React, { useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { checkInApi, checkInKeys } from '../api/checkInApi';
import { timeAt } from '../helpers/checkInText';
import type { CheckIn } from '../types';

const UndoDialog: React.FC<{ eventId: string; checkIn: CheckIn | null; onClose: () => void }> = ({
    eventId,
    checkIn,
    onClose,
}) => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const [reason, setReason] = useState('');
    const undo = useMutation({
        mutationFn: () => checkInApi.reverse(eventId, checkIn?.id ?? '', reason.trim()),
        onSuccess: async () => {
            await queryClient.invalidateQueries({ queryKey: checkInKeys.all(eventId) });
            showSuccess('Check-in undone.');
            setReason('');
            onClose();
        },
    });

    return (
        <Dialog
            open={checkIn !== null}
            onClose={onClose}
            aria-labelledby='undo-title'
            fullWidth
            maxWidth='xs'
        >
            <DialogTitle id='undo-title'>Undo check-in?</DialogTitle>
            <DialogContent>
                <Stack spacing={2}>
                    <DialogContentText>
                        {checkIn?.attendeeName} ({checkIn?.ticketCode}) will be able to check in
                        again. The reason is kept with the event’s records.
                    </DialogContentText>
                    <TextField
                        label='Reason'
                        required
                        value={reason}
                        onChange={(e) => setReason(e.target.value)}
                        slotProps={{ htmlInput: { maxLength: 500 } }}
                        autoFocus
                    />
                    <ApiErrorAlert error={undo.error} />
                </Stack>
            </DialogContent>
            <DialogActions>
                <Button onClick={onClose}>Keep it</Button>
                <Button
                    variant='contained'
                    color='error'
                    disabled={reason.trim() === '' || undo.isPending}
                    onClick={() => undo.mutate()}
                >
                    Undo check-in
                </Button>
            </DialogActions>
        </Dialog>
    );
};

/** The latest check-ins, so a mistaken one can be undone straight away. */
export const RecentCheckIns: React.FC<{ eventId: string; timeZoneId: string }> = ({
    eventId,
    timeZoneId,
}) => {
    const [undoing, setUndoing] = useState<CheckIn | null>(null);
    const recent = useQuery({
        queryKey: checkInKeys.recent(eventId),
        queryFn: () => checkInApi.list(eventId, 1, 10),
    });
    const items = recent.data?.items ?? [];

    return (
        <Stack component='section' spacing={1} aria-labelledby='recent-heading'>
            <Typography id='recent-heading' variant='h5' component='h2'>
                Recent check-ins
            </Typography>
            <ApiErrorAlert error={recent.error} />
            {recent.isSuccess && items.length === 0 ? (
                <Typography color='text.secondary'>No one has checked in yet.</Typography>
            ) : null}
            <Box
                component='ol'
                sx={{ m: 0, p: 0, listStyle: 'none' }}
                aria-label='Recent check-ins'
            >
                {items.map((c) => (
                    <Box
                        component='li'
                        key={c.id}
                        sx={{
                            display: 'flex',
                            gap: 1.5,
                            alignItems: 'center',
                            justifyContent: 'space-between',
                            py: 1,
                            borderBottom: 1,
                            borderColor: 'divider',
                            opacity: c.status === 'Reversed' ? 0.6 : 1,
                        }}
                    >
                        <Box sx={{ minWidth: 0 }}>
                            <Typography sx={{ fontWeight: 600 }}>
                                {c.attendeeName}
                                {c.status === 'Reversed' ? ' (undone)' : ''}
                            </Typography>
                            <Typography variant='body2' color='text.secondary'>
                                {timeAt(c.checkedInAtUtc, timeZoneId)},{' '}
                                {c.method === 'QrScan' ? 'scanned' : 'by hand'}, by {c.checkedInBy}
                                {c.correctionReason ? `. Undone: ${c.correctionReason}` : ''}
                            </Typography>
                        </Box>
                        {c.status === 'Active' ? (
                            <Button
                                size='small'
                                onClick={() => setUndoing(c)}
                                aria-label={`Undo check-in of ${c.attendeeName}`}
                            >
                                Undo
                            </Button>
                        ) : null}
                    </Box>
                ))}
            </Box>
            <UndoDialog eventId={eventId} checkIn={undoing} onClose={() => setUndoing(null)} />
        </Stack>
    );
};

export default RecentCheckIns;
