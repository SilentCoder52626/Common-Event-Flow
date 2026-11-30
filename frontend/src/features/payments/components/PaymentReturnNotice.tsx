import { Alert, Button, CircularProgress, Typography } from '@mui/material';
import React from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { formatMoney } from '~features/organizer/helpers/money';
import { providerName } from '../helpers/payments';
import type { PaymentReturnState } from '../hooks/usePaymentReturn';

interface PaymentReturnNoticeProps {
    state: PaymentReturnState;
    /** The payer left the provider's page without paying (the provider's cancel or failure page). */
    cancelled: boolean;
    /** The booking still waits for payment, so paying again is possible. */
    canPayAgain: boolean;
    onDismiss: () => void;
}

/**
 * What became of the payment the payer just came back from, as the server verified it with the
 * provider. Only the server's answer is shown; the return itself is never taken as proof.
 */
export const PaymentReturnNotice: React.FC<PaymentReturnNoticeProps> = ({
    state,
    cancelled,
    canPayAgain,
    onDismiss,
}) => {
    const { payment, waiting, stalled, error, checkAgain, checking } = state;
    const dismiss = (
        <Button color='inherit' size='small' onClick={onDismiss}>
            Dismiss
        </Button>
    );

    if (error && !payment) {
        return <ApiErrorAlert error={error} />;
    }
    if (!payment || waiting) {
        const who = payment ? providerName(payment.provider) : 'the payment provider';
        return (
            <Alert
                severity='info'
                role='status'
                icon={<CircularProgress size={20} aria-hidden />}
                sx={{ alignItems: 'center' }}
            >
                {cancelled
                    ? `You came back without finishing the payment. Checking with ${who} in case it went through…`
                    : `Checking your payment with ${who}. This page updates by itself.`}
            </Alert>
        );
    }

    const who = providerName(payment.provider);
    if (stalled) {
        return (
            <Alert
                severity='warning'
                role='status'
                action={
                    <Button color='inherit' size='small' onClick={checkAgain} disabled={checking}>
                        {checking ? 'Checking…' : 'Check again'}
                    </Button>
                }
            >
                <Typography sx={{ fontWeight: 600 }}>No confirmation from {who} yet.</Typography>
                <Typography variant='body2'>
                    If you paid, it is matched automatically within a few minutes and this booking
                    updates. Please do not pay twice.
                </Typography>
            </Alert>
        );
    }

    switch (payment.status) {
        case 'Succeeded':
            return (
                <Alert severity='success' role='status' action={dismiss}>
                    Payment of {formatMoney(payment.amount, payment.currencyCode)} received.
                </Alert>
            );
        case 'Failed':
            return (
                <Alert severity='error' role='status' action={dismiss}>
                    <Typography sx={{ fontWeight: 600 }}>
                        The payment did not go through.
                    </Typography>
                    <Typography variant='body2'>
                        {payment.failureMessage ? `${payment.failureMessage} ` : ''}
                        {canPayAgain ? 'Your places are still held; you can try again below.' : ''}
                    </Typography>
                </Alert>
            );
        case 'Cancelled':
            return (
                <Alert severity='info' role='status' action={dismiss}>
                    The payment was not completed.{' '}
                    {canPayAgain ? 'Your places are still held; you can pay below.' : ''}
                </Alert>
            );
        default:
            // Under review, or refunded since: the booking's own status says what happens next.
            return null;
    }
};

export default PaymentReturnNotice;
