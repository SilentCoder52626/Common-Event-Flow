import {
    Alert,
    Button,
    Chip,
    FormControl,
    FormControlLabel,
    FormLabel,
    Radio,
    RadioGroup,
    Stack,
    Typography,
} from '@mui/material';
import { useMutation, useSuspenseQuery } from '@tanstack/react-query';
import React, { useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { formatMoney } from '~features/organizer/helpers/money';
import { paymentKeys, paymentsApi } from '../api/paymentsApi';
import { goToProvider, newAttemptKey, providerName } from '../helpers/payments';
import type { PaymentMethod } from '../types';

interface PayPanelProps {
    bookingId: string;
    amount: number;
    currencyCode: string;
    /** A payment the payer started earlier and has not finished (they may still be paying). */
    unfinished?: { provider: string; startedAtLabel: string } | null;
}

/** The default choice: a real method over the test one. */
const preferred = (methods: PaymentMethod[]): string =>
    (methods.find((m) => !m.isSimulated) ?? methods[0])?.code ?? '';

/**
 * Pay for a held booking: choose a method, then continue on the provider's own page. Every click
 * is a new attempt with its own key (eSewa refuses a repeated transaction).
 */
export const PayPanel: React.FC<PayPanelProps> = ({
    bookingId,
    amount,
    currencyCode,
    unfinished,
}) => {
    const { data: methods } = useSuspenseQuery({
        queryKey: paymentKeys.methods,
        queryFn: paymentsApi.methods,
        staleTime: 5 * 60_000,
    });
    const [choice, setChoice] = useState(() => preferred(methods));
    const [leaving, setLeaving] = useState(false);
    const start = useMutation({
        mutationFn: (provider: string) => paymentsApi.start(bookingId, provider, newAttemptKey()),
        onSuccess: (payment) => {
            if (payment.redirect) {
                setLeaving(true);
                goToProvider(payment.redirect);
            }
        },
    });

    if (methods.length === 0) {
        return (
            <Alert severity='warning' role='status'>
                Online payment is not available right now. Your places stay held until the time
                above; please try again shortly.
            </Alert>
        );
    }

    const chosen = methods.find((m) => m.code === choice);
    const busy = start.isPending || leaving;
    return (
        <Stack component='section' spacing={2} aria-labelledby='pay-heading'>
            <Stack spacing={0.5}>
                <Typography id='pay-heading' variant='h4' component='h2'>
                    Pay {formatMoney(amount, currencyCode)}
                </Typography>
                <Typography variant='body2' color='text.secondary'>
                    Choose how to pay. Your places stay held while you finish.
                </Typography>
            </Stack>
            {unfinished ? (
                <Typography color='text.secondary'>
                    You started paying with {providerName(unfinished.provider)} at{' '}
                    {unfinished.startedAtLabel}. If you finished there, this booking updates by
                    itself within a few minutes; otherwise, pay again below.
                </Typography>
            ) : null}
            <FormControl>
                <FormLabel
                    id='pay-method-label'
                    sx={{ mb: 1, fontWeight: 600, color: 'text.primary' }}
                >
                    Payment method
                </FormLabel>
                <RadioGroup
                    aria-labelledby='pay-method-label'
                    sx={{ gap: 1 }}
                    value={choice}
                    onChange={(e) => setChoice(e.target.value)}
                >
                    {methods.map((m) => (
                        <FormControlLabel
                            key={m.code}
                            value={m.code}
                            disabled={busy}
                            control={<Radio />}
                            sx={{
                                m: 0,
                                pl: 0.5,
                                pr: 2,
                                py: 0.5,
                                border: 1,
                                borderColor: 'divider',
                                borderRadius: 1.5,
                                transition: 'border-color 150ms, background-color 150ms',
                                '&:has(input:checked)': {
                                    borderColor: 'text.primary',
                                    bgcolor: 'action.hover',
                                },
                            }}
                            label={
                                <Stack direction='row' spacing={1} alignItems='center'>
                                    <span>{m.name}</span>
                                    {m.isSimulated ? (
                                        <Chip
                                            size='small'
                                            variant='outlined'
                                            label='No real money'
                                        />
                                    ) : null}
                                </Stack>
                            }
                        />
                    ))}
                </RadioGroup>
            </FormControl>
            <ApiErrorAlert error={start.error} />
            <Stack spacing={1} alignItems='stretch'>
                <Button
                    variant='contained'
                    size='large'
                    disabled={busy || !chosen}
                    onClick={() => start.mutate(choice)}
                >
                    {busy && chosen
                        ? `Opening ${providerName(chosen.code)}…`
                        : `Pay ${formatMoney(amount, currencyCode)}`}
                </Button>
                <Typography variant='body2' color='text.secondary'>
                    {chosen?.isSimulated
                        ? 'You choose the outcome on a test page, then come back here.'
                        : `You finish on ${chosen ? providerName(chosen.code) : 'the provider'}'s page, then come back here.`}
                </Typography>
            </Stack>
        </Stack>
    );
};

export default PayPanel;
