import {
    Alert,
    Box,
    Button,
    Checkbox,
    Collapse,
    FormControlLabel,
    Link,
    Paper,
    Stack,
    TextField,
    Typography,
} from '@mui/material';
import { useMutation, useSuspenseQuery } from '@tanstack/react-query';
import React, { useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { formatMoney } from '~features/organizer/helpers/money';
import { paymentKeys, paymentsApi } from '../api/paymentsApi';
import { browser } from '../helpers/browser';
import type { SimulatedChoice, SimulatedSession } from '../types';

const finishedText: Record<Exclude<SimulatedSession['status'], 'Pending'>, string> = {
    Paid: 'paid',
    Failed: 'declined',
    Cancelled: 'cancelled',
};

const Gateway: React.FC<{ reference: string }> = ({ reference }) => {
    const { data: session } = useSuspenseQuery({
        queryKey: paymentKeys.simulated(reference),
        queryFn: () => paymentsApi.simulatedSession(reference),
    });
    const [showOptions, setShowOptions] = useState(false);
    const [paidAmount, setPaidAmount] = useState('');
    const [notify, setNotify] = useState(true);
    const [leaving, setLeaving] = useState(false);
    const complete = useMutation({
        mutationFn: (choice: SimulatedChoice) =>
            paymentsApi.completeSimulated(reference, {
                choice,
                sendCallback: notify,
                ...(choice === 'Pay' && paidAmount.trim() !== ''
                    ? { paidAmount: Number(paidAmount) }
                    : {}),
            }),
        onSuccess: ({ returnUrl }) => {
            setLeaving(true);
            browser.assign(returnUrl);
        },
    });
    const amount = formatMoney(session.amount, session.currencyCode);
    const busy = complete.isPending || leaving;
    const badAmount = paidAmount.trim() !== '' && !(Number(paidAmount) >= 0);

    return (
        <Paper
            variant='outlined'
            sx={{
                p: { xs: 3, sm: 4 },
                borderStyle: 'dashed',
                borderWidth: 2,
                maxWidth: 520,
                mx: 'auto',
            }}
        >
            <Stack spacing={3}>
                <Stack spacing={0.5}>
                    <Typography variant='h1' sx={{ fontSize: '1.75rem' }}>
                        Test payment
                    </Typography>
                    <Typography color='text.secondary'>
                        This page stands in for a payment provider while testing. No real money
                        moves.
                    </Typography>
                </Stack>

                <Box>
                    <Typography
                        sx={{
                            fontSize: '2.25rem',
                            fontWeight: 700,
                            fontVariantNumeric: 'tabular-nums',
                        }}
                    >
                        {amount}
                    </Typography>
                    <Typography color='text.secondary'>
                        Booking {session.bookingNumber}, payment {session.reference}
                    </Typography>
                </Box>

                {session.status !== 'Pending' ? (
                    <Alert
                        severity='info'
                        action={
                            <Button
                                color='inherit'
                                size='small'
                                onClick={() =>
                                    browser.assign(
                                        session.status === 'Cancelled'
                                            ? session.cancelUrl
                                            : session.returnUrl,
                                    )
                                }
                            >
                                Back to booking
                            </Button>
                        }
                    >
                        This test payment was already {finishedText[session.status]}.
                    </Alert>
                ) : (
                    <>
                        <ApiErrorAlert error={complete.error} />
                        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
                            <Button
                                variant='contained'
                                size='large'
                                disabled={busy || badAmount}
                                onClick={() => complete.mutate('Pay')}
                            >
                                Pay {amount}
                            </Button>
                            <Button
                                variant='outlined'
                                size='large'
                                disabled={busy}
                                onClick={() => complete.mutate('Fail')}
                            >
                                Decline payment
                            </Button>
                        </Stack>
                        <Button
                            variant='text'
                            disabled={busy}
                            onClick={() => complete.mutate('Cancel')}
                            sx={{ alignSelf: 'flex-start' }}
                        >
                            Cancel and go back
                        </Button>

                        <Box>
                            <Link
                                component='button'
                                type='button'
                                onClick={() => setShowOptions((v) => !v)}
                                aria-expanded={showOptions}
                                aria-controls='test-options'
                            >
                                {showOptions ? 'Hide test options' : 'Test options'}
                            </Link>
                            <Collapse in={showOptions} id='test-options'>
                                <Stack spacing={2} sx={{ pt: 2 }}>
                                    <TextField
                                        label='Amount the provider reports'
                                        type='number'
                                        value={paidAmount}
                                        onChange={(e) => setPaidAmount(e.target.value)}
                                        error={badAmount}
                                        helperText={
                                            badAmount
                                                ? 'Enter 0 or more.'
                                                : `Leave empty to pay exactly ${amount}. A different amount sends the booking for review.`
                                        }
                                        slotProps={{ htmlInput: { min: 0, step: 'any' } }}
                                    />
                                    <FormControlLabel
                                        control={
                                            <Checkbox
                                                checked={notify}
                                                onChange={(e) => setNotify(e.target.checked)}
                                            />
                                        }
                                        label='Notify the platform right away (unticked: only the check on return or the background re-check finds out)'
                                    />
                                </Stack>
                            </Collapse>
                        </Box>
                    </>
                )}
            </Stack>
        </Paper>
    );
};

/** The simulated provider's payment page (test money only; the server refuses it in production). */
export const SimulatedGatewayPage: React.FC<{ reference: string }> = ({ reference }) => (
    <QueryErrorBoundary fallbackTitle='Could not open this test payment.'>
        <SuspenseLoader minHeight={320} label='Loading test payment'>
            <Gateway reference={reference} />
        </SuspenseLoader>
    </QueryErrorBoundary>
);

export default SimulatedGatewayPage;
