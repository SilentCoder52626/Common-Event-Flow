import { zodResolver } from '@hookform/resolvers/zod';
import {
    Alert,
    Button,
    FormControlLabel,
    FormHelperText,
    InputAdornment,
    Stack,
    Switch,
    TextField,
    Typography,
} from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import React, { useMemo } from 'react';
import { Controller, useForm, useWatch } from 'react-hook-form';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { applyServerFieldErrors } from '@/lib/forms';
import { organizerEventKeys } from '../api/organizerEventsApi';
import { eventPolicyApi } from '../api/eventMediaApi';
import {
    describePolicy,
    PolicyLimits,
    policyFormFields,
    policyFormSchema,
    policyFromEvent,
    toPolicyRequest,
    type PolicyFormValues,
} from '../helpers/policyForm';
import type { OrganizerEvent } from '../types';
import { FormSection } from './EventDetailsForm';
import { StaleVersionAlert } from './StaleVersionAlert';

/** Cancellation and refund rules. Each change is a new version; bookings keep the one they were made under. */
export const PolicyTab: React.FC<{ event: OrganizerEvent; readOnly: boolean }> = ({
    event,
    readOnly,
}) => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const values = useMemo(() => policyFromEvent(event.policy), [event.policy]);
    const {
        control,
        register,
        handleSubmit,
        setError,
        formState: { errors, isDirty },
    } = useForm<PolicyFormValues>({
        resolver: zodResolver(policyFormSchema),
        values,
        disabled: readOnly,
    });
    const watched = useWatch({ control }) as PolicyFormValues;
    const allowed = watched.attendeeCancellationAllowed;

    const save = useMutation({
        mutationFn: (v: PolicyFormValues) =>
            eventPolicyApi.update(event.id, toPolicyRequest(v, event.policy?.version ?? 0)),
        onSuccess: async () => {
            await queryClient.invalidateQueries({
                queryKey: organizerEventKeys.detail(event.id),
                exact: true,
            });
            showSuccess('Policy saved. New bookings follow it; earlier bookings keep their terms.');
        },
        onError: (error) => {
            applyServerFieldErrors(toApiError(error), setError, policyFormFields);
        },
    });
    const apiError = save.error ? toApiError(save.error) : null;
    const stale = apiError?.code === 'STALE_VERSION';
    const generalError =
        apiError && !stale && Object.keys(apiError.fieldErrors).length === 0 ? save.error : null;

    const toggle = (
        name:
            | 'attendeeCancellationAllowed'
            | 'organizerMayCancelBookings'
            | 'releaseInventoryOnCancellation',
        label: string,
        hint: string,
    ) => (
        <Controller
            control={control}
            name={name}
            render={({ field }) => (
                <Stack>
                    <FormControlLabel
                        control={
                            <Switch
                                checked={field.value}
                                onChange={(e) => field.onChange(e.target.checked)}
                                disabled={readOnly}
                            />
                        }
                        label={label}
                    />
                    <FormHelperText sx={{ mt: 0, ml: 6 }}>{hint}</FormHelperText>
                </Stack>
            )}
        />
    );

    return (
        <Stack
            spacing={4}
            component='form'
            noValidate
            aria-label='Cancellation policy'
            onSubmit={handleSubmit((v) => save.mutate(v))}
        >
            {stale ? (
                <StaleVersionAlert
                    what='policy'
                    onLoadLatest={() => {
                        save.reset();
                        void queryClient.invalidateQueries({
                            queryKey: organizerEventKeys.detail(event.id),
                            exact: true,
                        });
                    }}
                />
            ) : null}
            <ApiErrorAlert error={generalError} title='The policy could not be saved.' />

            <Alert severity='info' role='status'>
                <strong>Attendees will see:</strong> {describePolicy(watched)}
            </Alert>

            <FormSection title='Attendee cancellations'>
                {toggle(
                    'attendeeCancellationAllowed',
                    'Attendees may cancel their booking',
                    'Up to the deadline below.',
                )}
                {allowed ? (
                    <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                        <TextField
                            {...register('cancellationDeadlineHours')}
                            label='Deadline'
                            inputMode='numeric'
                            error={!!errors.cancellationDeadlineHours}
                            helperText={
                                errors.cancellationDeadlineHours?.message ??
                                '0 = until the event starts; 24 = a day before.'
                            }
                            slotProps={{
                                input: {
                                    endAdornment: (
                                        <InputAdornment position='end'>hours before</InputAdornment>
                                    ),
                                },
                            }}
                            sx={{ maxWidth: 280 }}
                        />
                        <TextField
                            {...register('refundPercent')}
                            label='Refund'
                            inputMode='numeric'
                            error={!!errors.refundPercent}
                            helperText={
                                errors.refundPercent?.message ?? '0 = no refund, 100 = full refund.'
                            }
                            slotProps={{
                                input: {
                                    endAdornment: <InputAdornment position='end'>%</InputAdornment>,
                                },
                            }}
                            sx={{ maxWidth: 200 }}
                        />
                    </Stack>
                ) : null}
            </FormSection>

            <FormSection title='Your options'>
                {toggle(
                    'organizerMayCancelBookings',
                    'You may cancel individual bookings',
                    'For example a duplicate or a no-show policy breach.',
                )}
                {toggle(
                    'releaseInventoryOnCancellation',
                    'Cancelled places go back on sale',
                    'Otherwise they stay taken.',
                )}
            </FormSection>

            <FormSection
                title='Terms (optional)'
                hint='Anything else attendees should know, shown with the policy.'
            >
                <TextField
                    {...register('terms')}
                    label='Terms'
                    multiline
                    minRows={4}
                    error={!!errors.terms}
                    helperText={errors.terms?.message}
                    slotProps={{ htmlInput: { maxLength: PolicyLimits.termsMax } }}
                />
            </FormSection>

            {event.policy ? (
                <Typography variant='body2' color='text.secondary'>
                    Version {event.policy.version}. Changes create a new version; bookings keep the
                    terms they were made under.
                </Typography>
            ) : null}
            {readOnly ? null : (
                <Stack direction='row'>
                    <Button type='submit' variant='contained' disabled={!isDirty || save.isPending}>
                        {save.isPending ? 'Saving…' : 'Save policy'}
                    </Button>
                </Stack>
            )}
        </Stack>
    );
};

export default PolicyTab;
