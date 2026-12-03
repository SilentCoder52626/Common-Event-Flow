import { zodResolver } from '@hookform/resolvers/zod';
import {
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogTitle,
    FormControlLabel,
    InputAdornment,
    Radio,
    RadioGroup,
    Stack,
    TextField,
    Typography,
} from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import React, { useId, useMemo } from 'react';
import { Controller, useForm, useWatch } from 'react-hook-form';
import { z } from 'zod';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { applyServerFieldErrors } from '@/lib/forms';
import { fitsDecimals, formatMoney } from '~features/organizer/helpers/money';
import { adminApi, adminKeys } from '../api/adminApi';
import type { AdminPayment } from '../types';
import { reasonField } from '../helpers/reason';
import { ReasonInput } from './ReasonDialog';

/** All, or a part no larger than what is left, in at most two decimal places. */
const refundSchema = (left: number, currencyCode: string) =>
    z
        .object({
            scope: z.enum(['all', 'part']),
            amount: z.string(),
            reason: reasonField,
        })
        .superRefine((v, ctx) => {
            if (v.scope === 'all') return;
            const amount = Number(v.amount);
            if (!v.amount.trim() || !Number.isFinite(amount) || amount <= 0) {
                ctx.addIssue({ code: 'custom', path: ['amount'], message: 'Enter an amount' });
            } else if (amount > left) {
                ctx.addIssue({
                    code: 'custom',
                    path: ['amount'],
                    message: `At most ${formatMoney(left, currencyCode)}`,
                });
            } else if (!fitsDecimals(v.amount, 2)) {
                ctx.addIssue({
                    code: 'custom',
                    path: ['amount'],
                    message: 'At most 2 decimal places',
                });
            }
        });
type RefundForm = z.infer<ReturnType<typeof refundSchema>>;

interface RefundDialogProps {
    payment: AdminPayment;
    onClose: () => void;
}

/** Refunds all or part of what is left of a payment, with a reason (FR-PAY-13). */
export const RefundDialog: React.FC<RefundDialogProps> = ({ payment, onClose }) => {
    const titleId = useId();
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const left = Math.round((payment.amount - payment.refundedAmount) * 100) / 100;
    const schema = useMemo(
        () => refundSchema(left, payment.currencyCode),
        [left, payment.currencyCode],
    );
    const {
        register,
        control,
        handleSubmit,
        setError,
        formState: { errors },
    } = useForm<RefundForm>({
        resolver: zodResolver(schema),
        defaultValues: { scope: 'all', amount: '', reason: '' },
    });
    const scope = useWatch({ control, name: 'scope' });

    const refund = useMutation({
        mutationFn: (v: RefundForm) =>
            adminApi.refundPayment(payment.id, {
                ...(v.scope === 'part' ? { amount: Number(v.amount) } : {}),
                reason: v.reason.trim(),
            }),
        onSuccess: async (r) => {
            await Promise.all([
                queryClient.invalidateQueries({ queryKey: adminKeys.paymentsAll }),
                queryClient.invalidateQueries({ queryKey: adminKeys.bookingsAll }),
                queryClient.invalidateQueries({ queryKey: adminKeys.auditAll }),
            ]);
            showSuccess(
                r.status === 'Failed'
                    ? `The provider refused the refund of ${formatMoney(r.amount, r.currencyCode)}.`
                    : `Refund of ${formatMoney(r.amount, r.currencyCode)} requested.`,
            );
            onClose();
        },
        onError: (error) => {
            applyServerFieldErrors(toApiError(error), setError, ['amount', 'reason']);
        },
    });
    const apiError = refund.error ? toApiError(refund.error) : null;
    const generalError =
        apiError && !apiError.fieldErrors.amount && !apiError.fieldErrors.reason
            ? refund.error
            : null;

    return (
        <Dialog
            open
            onClose={refund.isPending ? undefined : onClose}
            fullWidth
            maxWidth='sm'
            aria-labelledby={titleId}
        >
            <Stack component='form' noValidate onSubmit={handleSubmit((v) => refund.mutate(v))}>
                <DialogTitle id={titleId}>Refund booking {payment.bookingNumber}</DialogTitle>
                <DialogContent>
                    <Stack spacing={2.5} sx={{ pt: 1 }}>
                        <Typography>
                            {formatMoney(payment.amount, payment.currencyCode)} was paid
                            {payment.refundedAmount > 0
                                ? `, of which ${formatMoney(payment.refundedAmount, payment.currencyCode)} is already refunded`
                                : ''}
                            . The money goes back through the provider to {payment.payerEmail}. The
                            booking itself stays as it is.
                        </Typography>
                        <ApiErrorAlert error={generalError} />
                        <Controller
                            control={control}
                            name='scope'
                            render={({ field }) => (
                                <RadioGroup {...field} aria-label='How much to refund'>
                                    <FormControlLabel
                                        value='all'
                                        control={<Radio />}
                                        label={`Everything left: ${formatMoney(left, payment.currencyCode)}`}
                                    />
                                    <FormControlLabel
                                        value='part'
                                        control={<Radio />}
                                        label='Part of it'
                                    />
                                </RadioGroup>
                            )}
                        />
                        {scope === 'part' ? (
                            <TextField
                                {...register('amount')}
                                label='Amount'
                                inputMode='decimal'
                                autoFocus
                                error={!!errors.amount}
                                helperText={errors.amount?.message}
                                sx={{ maxWidth: 240 }}
                                slotProps={{
                                    input: {
                                        startAdornment: (
                                            <InputAdornment position='start'>
                                                {payment.currencyCode}
                                            </InputAdornment>
                                        ),
                                    },
                                }}
                            />
                        ) : null}
                        <ReasonInput
                            register={register}
                            control={control}
                            errors={errors}
                            helper='Kept with the refund and in the audit log.'
                        />
                    </Stack>
                </DialogContent>
                <DialogActions>
                    <Button onClick={onClose} disabled={refund.isPending}>
                        Cancel
                    </Button>
                    <Button type='submit' variant='contained' disabled={refund.isPending}>
                        {refund.isPending ? 'Refunding…' : 'Refund'}
                    </Button>
                </DialogActions>
            </Stack>
        </Dialog>
    );
};

export default RefundDialog;
