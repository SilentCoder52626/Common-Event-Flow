import { zodResolver } from '@hookform/resolvers/zod';
import LockOutlined from '@mui/icons-material/LockOutlined';
import {
    Alert,
    Button,
    FormControl,
    FormControlLabel,
    FormLabel,
    MenuItem,
    Radio,
    RadioGroup,
    Stack,
    TextField,
} from '@mui/material';
import { useMutation } from '@tanstack/react-query';
import React, { useMemo } from 'react';
import { Controller, useForm, useWatch } from 'react-hook-form';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { applyMappedServerErrors } from '@/lib/forms';
import { organizerEventsApi } from '../api/organizerEventsApi';
import { modeLabels } from '../helpers/eventLabels';
import {
    countryName,
    LocationLimits,
    locationFormSchema,
    locationFromEvent,
    locationServerFields,
    meetingPlatformLabels,
    toLocationRequest,
    type LocationFormValues,
} from '../helpers/locationForm';
import { useEventCache } from '../hooks/useEventCache';
import type { OrganizerEvent } from '../types';
import { FormSection } from './EventDetailsForm';

/** Where the event happens: the venue (public) and/or the online access (private join details). */
export const EventLocationForm: React.FC<{ event: OrganizerEvent; readOnly: boolean }> = ({
    event,
    readOnly,
}) => {
    const cacheEvent = useEventCache();
    const { showSuccess } = useMuiSnackbar();
    const values = useMemo(() => locationFromEvent(event), [event]);

    const {
        control,
        register,
        handleSubmit,
        setError,
        formState: { errors, isDirty },
    } = useForm<LocationFormValues>({
        resolver: zodResolver(locationFormSchema),
        values,
        disabled: readOnly,
    });
    const mode = useWatch({ control, name: 'mode' });
    const countryCode = useWatch({ control, name: 'countryCode' });

    const save = useMutation({
        mutationFn: (v: LocationFormValues) =>
            organizerEventsApi.setLocation(event.id, toLocationRequest(v)),
        onSuccess: async (updated) => {
            await cacheEvent(updated);
            showSuccess('Location saved.');
        },
        onError: (error) => {
            applyMappedServerErrors(toApiError(error), setError, locationServerFields);
        },
    });
    const generalError =
        save.error && Object.keys(toApiError(save.error).fieldErrors).length === 0
            ? save.error
            : null;
    const text = (name: keyof LocationFormValues, label: string, max: number, required = false) => (
        <TextField
            {...register(name)}
            label={label}
            required={required}
            error={!!errors[name]}
            helperText={errors[name]?.message}
            slotProps={{ htmlInput: { maxLength: max } }}
            fullWidth
        />
    );

    return (
        <Stack
            spacing={4}
            component='form'
            noValidate
            aria-label='Event location'
            onSubmit={handleSubmit((v) => save.mutate(v))}
        >
            <ApiErrorAlert error={generalError} title='The location could not be saved.' />
            <Controller
                control={control}
                name='mode'
                render={({ field }) => (
                    <FormControl disabled={readOnly}>
                        <FormLabel id='location-mode-label'>The event happens</FormLabel>
                        <RadioGroup {...field} row aria-labelledby='location-mode-label'>
                            {Object.entries(modeLabels).map(([value, label]) => (
                                <FormControlLabel
                                    key={value}
                                    value={value}
                                    control={<Radio />}
                                    label={label}
                                />
                            ))}
                        </RadioGroup>
                    </FormControl>
                )}
            />

            {mode !== 'Online' ? (
                <FormSection title='Venue' hint='Shown on the public event page.'>
                    {text('venueName', 'Venue name', LocationLimits.venueName, true)}
                    {text('addressLine', 'Address', LocationLimits.addressLine, true)}
                    <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                        {text('city', 'City', LocationLimits.city, true)}
                        {text('region', 'Region or province (optional)', LocationLimits.region)}
                        <TextField
                            {...register('countryCode')}
                            label='Country code'
                            required
                            sx={{ minWidth: 160 }}
                            error={!!errors.countryCode}
                            helperText={
                                errors.countryCode?.message ?? countryName(countryCode) ?? 'e.g. NP'
                            }
                            slotProps={{
                                htmlInput: { maxLength: 2, style: { textTransform: 'uppercase' } },
                            }}
                        />
                    </Stack>
                    <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                        <TextField
                            {...register('latitude')}
                            label='Latitude (optional)'
                            inputMode='decimal'
                            fullWidth
                            error={!!errors.latitude}
                            helperText={errors.latitude?.message ?? 'For the map pin.'}
                        />
                        <TextField
                            {...register('longitude')}
                            label='Longitude (optional)'
                            inputMode='decimal'
                            fullWidth
                            error={!!errors.longitude}
                            helperText={errors.longitude?.message}
                        />
                    </Stack>
                    <TextField
                        {...register('venueInstructions')}
                        label='Directions for attendees (optional)'
                        multiline
                        minRows={2}
                        error={!!errors.venueInstructions}
                        helperText={errors.venueInstructions?.message ?? 'e.g. entrance, parking.'}
                        slotProps={{ htmlInput: { maxLength: LocationLimits.instructions } }}
                    />
                </FormSection>
            ) : null}

            {mode !== 'Physical' ? (
                <FormSection title='Online access'>
                    <Alert severity='info' role='note' icon={<LockOutlined />}>
                        The join link and instructions are private. They never appear on the public
                        event page; attendees get them after booking.
                    </Alert>
                    <Controller
                        control={control}
                        name='platform'
                        render={({ field, fieldState }) => (
                            <TextField
                                {...field}
                                select
                                label='Platform'
                                required
                                sx={{ maxWidth: 320 }}
                                error={!!fieldState.error}
                                helperText={fieldState.error?.message}
                            >
                                {Object.entries(meetingPlatformLabels).map(([value, label]) => (
                                    <MenuItem key={value} value={value}>
                                        {label}
                                    </MenuItem>
                                ))}
                            </TextField>
                        )}
                    />
                    <TextField
                        {...register('joinUrl')}
                        label='Join link'
                        type='url'
                        placeholder='https://'
                        error={!!errors.joinUrl}
                        helperText={errors.joinUrl?.message ?? 'Needed before publishing.'}
                        slotProps={{ htmlInput: { maxLength: LocationLimits.joinUrl } }}
                    />
                    <TextField
                        {...register('joinInstructions')}
                        label='Join instructions (optional)'
                        multiline
                        minRows={2}
                        error={!!errors.joinInstructions}
                        helperText={errors.joinInstructions?.message ?? 'e.g. passcode or dial-in.'}
                        slotProps={{ htmlInput: { maxLength: LocationLimits.joinInstructions } }}
                    />
                </FormSection>
            ) : null}

            {readOnly ? null : (
                <Stack direction='row'>
                    <Button type='submit' variant='contained' disabled={!isDirty || save.isPending}>
                        {save.isPending ? 'Saving…' : 'Save location'}
                    </Button>
                </Stack>
            )}
        </Stack>
    );
};

export default EventLocationForm;
