import {
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogContentText,
    DialogTitle,
    Stack,
    TextField,
} from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import React, { useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { eventsQueryKeys } from '~features/events/api/eventsApi';
import { formatMoney } from '~features/organizer/helpers/money';
import { moneyReceived, policyRefund } from '~features/payments/helpers/payments';
import { bookingKeys, bookingsApi } from '../api/bookingsApi';
import type { BookingDetail } from '../types';

/** Confirms a cancellation; the reason is optional and goes to the organizer. */
export const CancelBookingDialog: React.FC<{
    detail: BookingDetail;
    open: boolean;
    onClose: () => void;
}> = ({ detail, open, onClose }) => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const [reason, setReason] = useState('');
    const cancel = useMutation({
        mutationFn: () =>
            bookingsApi.cancel(detail.booking.id, reason.trim() === '' ? null : reason.trim()),
        onSuccess: async (updated) => {
            queryClient.setQueryData(bookingKeys.detail(detail.booking.id), updated);
            await Promise.all([
                queryClient.invalidateQueries({ queryKey: bookingKeys.lists }),
                queryClient.invalidateQueries({
                    queryKey: eventsQueryKeys.availability(detail.event.id),
                }),
            ]);
            showSuccess('Booking cancelled.');
            onClose();
        },
    });
    const unpaid = detail.booking.status === 'PendingPayment';
    const paid = detail.payment && moneyReceived(detail.payment.status) ? detail.payment : null;
    const refund = paid
        ? policyRefund(
              paid.amount,
              paid.refundedAmount,
              detail.policy.refundPercent,
              paid.currencyCode,
          )
        : 0;

    return (
        <Dialog
            open={open}
            onClose={onClose}
            aria-labelledby='cancel-booking-title'
            fullWidth
            maxWidth='sm'
        >
            <DialogTitle id='cancel-booking-title'>
                Cancel booking {detail.booking.bookingNumber}?
            </DialogTitle>
            <DialogContent>
                <Stack spacing={2}>
                    <DialogContentText>
                        {unpaid
                            ? 'Your reserved places will be released for others to book.'
                            : `This event's policy: ${detail.policy.summary}`}{' '}
                        This cannot be undone.
                    </DialogContentText>
                    {paid ? (
                        <DialogContentText sx={{ fontWeight: 600, color: 'text.primary' }}>
                            {refund > 0
                                ? `You get ${formatMoney(refund, paid.currencyCode)} back, to the account you paid with.`
                                : 'You will not get a refund.'}
                        </DialogContentText>
                    ) : null}
                    <TextField
                        label='Reason (optional)'
                        multiline
                        minRows={2}
                        value={reason}
                        onChange={(e) => setReason(e.target.value)}
                        slotProps={{ htmlInput: { maxLength: 500 } }}
                        helperText='Shared with the organizer.'
                    />
                    <ApiErrorAlert error={cancel.error} />
                </Stack>
            </DialogContent>
            <DialogActions>
                <Button onClick={onClose}>Keep booking</Button>
                <Button
                    color='error'
                    variant='contained'
                    disabled={cancel.isPending}
                    onClick={() => cancel.mutate()}
                >
                    Cancel booking
                </Button>
            </DialogActions>
        </Dialog>
    );
};

export default CancelBookingDialog;
