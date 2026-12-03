import { zodResolver } from '@hookform/resolvers/zod';
import {
    Alert,
    Box,
    Button,
    Chip,
    FormControlLabel,
    Stack,
    Switch,
    TextField,
    Typography,
} from '@mui/material';
import { useMutation, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import React, { useMemo } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { z } from 'zod';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { applyServerFieldErrors } from '@/lib/forms';
import { formatMoney } from '~features/organizer/helpers/money';
import { adminApi, adminKeys } from '../api/adminApi';
import { formatInstant } from '../helpers/format';
import type { AdjustableSetting, PlatformSettings } from '../types';
import { FactList, Section } from './AdminParts';
import { reasonField } from '../helpers/reason';
import { ReasonInput } from './ReasonDialog';

/** Empty follows configuration; otherwise a whole number within the setting's range. */
const overrideField = (s: AdjustableSetting) =>
    z
        .string()
        .trim()
        .refine((v) => v === '' || (/^\d+$/.test(v) && Number(v) >= s.min && Number(v) <= s.max), {
            message: `A whole number from ${s.min} to ${s.max}, or empty for the configured ${s.configured}`,
        });

const schemaFor = (settings: PlatformSettings) =>
    z.object({
        reservationMinutes: overrideField(settings.reservationMinutes),
        maxPlacesPerUserPerEvent: overrideField(settings.maxPlacesPerUserPerEvent),
        /** Provider code → taking new payments. */
        accepting: z.record(z.string(), z.boolean()),
        reason: reasonField,
    });
type SettingsForm = z.infer<ReturnType<typeof schemaFor>>;

const formValues = (s: PlatformSettings): SettingsForm => ({
    reservationMinutes: s.reservationMinutes.override?.toString() ?? '',
    maxPlacesPerUserPerEvent: s.maxPlacesPerUserPerEvent.override?.toString() ?? '',
    accepting: Object.fromEntries(s.providers.map((p) => [p.code, !p.paused])),
    reason: '',
});

const inForce = (s: AdjustableSetting, unit: (n: number) => string): string =>
    s.override === null
        ? `In force: ${unit(s.value)}, as configured.`
        : `In force: ${unit(s.value)}. Configured: ${unit(s.configured)}; leave empty to go back to it.`;

const minutes = (n: number): string => (n === 1 ? '1 minute' : `${n} minutes`);
const places = (n: number): string => (n === 1 ? '1 place' : `${n.toLocaleString()} places`);

const SettingsEditor: React.FC = () => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const { data } = useSuspenseQuery({
        queryKey: adminKeys.settings,
        queryFn: adminApi.getSettings,
    });
    const schema = useMemo(() => schemaFor(data), [data]);
    const {
        register,
        control,
        handleSubmit,
        reset,
        setError,
        formState: { errors, dirtyFields },
    } = useForm<SettingsForm>({ resolver: zodResolver(schema), values: formValues(data) });
    // Only the settings count as a change; a reason alone changes nothing.
    const changed =
        !!dirtyFields.reservationMinutes ||
        !!dirtyFields.maxPlacesPerUserPerEvent ||
        Object.values(dirtyFields.accepting ?? {}).some(Boolean);

    const save = useMutation({
        mutationFn: (v: SettingsForm) =>
            adminApi.updateSettings({
                reservationMinutes: v.reservationMinutes ? Number(v.reservationMinutes) : null,
                maxPlacesPerUserPerEvent: v.maxPlacesPerUserPerEvent
                    ? Number(v.maxPlacesPerUserPerEvent)
                    : null,
                pausedProviders: Object.entries(v.accepting)
                    .filter(([, on]) => !on)
                    .map(([code]) => code),
                reason: v.reason.trim(),
            }),
        onSuccess: (saved) => {
            queryClient.setQueryData(adminKeys.settings, saved);
            void queryClient.invalidateQueries({ queryKey: adminKeys.auditAll });
            reset(formValues(saved));
            showSuccess('Settings saved. They apply to the next booking or payment.');
        },
        onError: (error) => {
            applyServerFieldErrors(toApiError(error), setError, [
                'reservationMinutes',
                'maxPlacesPerUserPerEvent',
                'reason',
            ]);
        },
    });
    const apiError = save.error ? toApiError(save.error) : null;
    const providerError = apiError?.fieldErrors.pausedProviders?.join(' ');
    const generalError =
        apiError && Object.keys(apiError.fieldErrors).length === 0 ? save.error : null;

    return (
        <Stack spacing={5}>
            <Stack
                component='form'
                noValidate
                spacing={4}
                onSubmit={handleSubmit((v) => save.mutate(v))}
            >
                <Section title='Bookings'>
                    <Stack spacing={3} sx={{ maxWidth: 560 }}>
                        <TextField
                            {...register('reservationMinutes')}
                            label='Hold unpaid places for (minutes)'
                            inputMode='numeric'
                            placeholder={String(data.reservationMinutes.configured)}
                            error={!!errors.reservationMinutes}
                            helperText={
                                errors.reservationMinutes?.message ??
                                inForce(data.reservationMinutes, minutes)
                            }
                            sx={{ maxWidth: 360 }}
                        />
                        <TextField
                            {...register('maxPlacesPerUserPerEvent')}
                            label='Most places one person can hold at an event'
                            inputMode='numeric'
                            placeholder={String(data.maxPlacesPerUserPerEvent.configured)}
                            error={!!errors.maxPlacesPerUserPerEvent}
                            helperText={
                                errors.maxPlacesPerUserPerEvent?.message ??
                                inForce(data.maxPlacesPerUserPerEvent, places)
                            }
                            sx={{ maxWidth: 360 }}
                        />
                        <Typography variant='body2' color='text.secondary'>
                            Changes apply to bookings made from now on. Places already held keep
                            their time.
                        </Typography>
                    </Stack>
                </Section>

                <Section title='Payment providers'>
                    <Stack spacing={1} sx={{ maxWidth: 560 }}>
                        <Typography color='text.secondary'>
                            Pause a provider during an outage. It stops being offered for new
                            payments; payments already started still complete, and refunds still go
                            through.
                        </Typography>
                        {data.providers.length === 0 ? (
                            <Typography>No providers are enabled in configuration.</Typography>
                        ) : (
                            data.providers.map((p) => (
                                <Controller
                                    key={p.code}
                                    control={control}
                                    name={`accepting.${p.code}`}
                                    render={({ field }) => (
                                        <FormControlLabel
                                            control={
                                                <Switch
                                                    checked={field.value ?? true}
                                                    onChange={(e) =>
                                                        field.onChange(e.target.checked)
                                                    }
                                                />
                                            }
                                            label={
                                                <Stack
                                                    direction='row'
                                                    spacing={1}
                                                    alignItems='center'
                                                >
                                                    <span>
                                                        {p.name}:{' '}
                                                        {field.value === false
                                                            ? 'paused'
                                                            : 'taking payments'}
                                                    </span>
                                                    {p.isSimulated ? (
                                                        <Chip size='small' label='Test money' />
                                                    ) : null}
                                                </Stack>
                                            }
                                        />
                                    )}
                                />
                            ))
                        )}
                        {providerError ? <Alert severity='error'>{providerError}</Alert> : null}
                        {data.providers.length > 0 && data.providers.every((p) => p.paused) ? (
                            <Alert severity='warning'>
                                Every provider is paused: nobody can pay for a booking right now.
                                Free bookings still work.
                            </Alert>
                        ) : null}
                    </Stack>
                </Section>

                <Stack spacing={2} sx={{ maxWidth: 560 }}>
                    <ApiErrorAlert error={generalError} />
                    <ReasonInput
                        register={register}
                        control={control}
                        errors={errors}
                        helper='Why you are changing them; kept in the audit log.'
                    />
                    <Stack direction='row' spacing={1.5} alignItems='center'>
                        <Button
                            type='submit'
                            variant='contained'
                            disabled={!changed || save.isPending}
                        >
                            {save.isPending ? 'Saving…' : 'Save settings'}
                        </Button>
                        <Button
                            type='button'
                            onClick={() => reset(formValues(data))}
                            disabled={!changed || save.isPending}
                        >
                            Discard changes
                        </Button>
                    </Stack>
                    <Typography variant='body2' color='text.secondary'>
                        {data.updatedAtUtc
                            ? `Last changed ${formatInstant(data.updatedAtUtc)}${data.updatedByName ? ` by ${data.updatedByName}` : ''}.`
                            : 'Never changed here: everything follows configuration.'}
                    </Typography>
                </Stack>
            </Stack>

            <Section title='Set in deployment configuration'>
                <Typography color='text.secondary' sx={{ mb: 2, maxWidth: 680 }}>
                    Money settings are changed with a deployment, not here, so every price stays
                    traceable to a release.
                </Typography>
                <Box sx={{ maxWidth: 680 }}>
                    <FactList
                        facts={[
                            ['Platform fee', `${data.platformFeePercent}% of each paid booking`],
                            [
                                'Fixed fee per booking',
                                Object.keys(data.platformFixedFee).length === 0
                                    ? 'None'
                                    : Object.entries(data.platformFixedFee)
                                          .map(([currency, amount]) =>
                                              formatMoney(amount, currency),
                                          )
                                          .join(', '),
                            ],
                            ['Tax', `${data.taxPercent}%`],
                            ['Currencies', data.currencies.join(', ')],
                        ]}
                    />
                </Box>
            </Section>
        </Stack>
    );
};

/** What administrators may change while the platform runs (FR-ADM-09). */
export const SettingsPage: React.FC = () => (
    <Stack spacing={3}>
        <Stack spacing={1}>
            <Typography variant='h1'>Settings</Typography>
            <Typography color='text.secondary' sx={{ maxWidth: 680 }}>
                Adjust booking limits and pause payment providers. Every change needs a reason and
                is kept in the audit log.
            </Typography>
        </Stack>
        <QueryErrorBoundary fallbackTitle='Could not load the settings.'>
            <SuspenseLoader minHeight={320} label='Loading the settings'>
                <SettingsEditor />
            </SuspenseLoader>
        </QueryErrorBoundary>
    </Stack>
);

export default SettingsPage;
