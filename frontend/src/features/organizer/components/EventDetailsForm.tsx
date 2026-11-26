import { zodResolver } from '@hookform/resolvers/zod';
import {
    Alert,
    Autocomplete,
    Button,
    FormControl,
    FormControlLabel,
    FormHelperText,
    FormLabel,
    MenuItem,
    Radio,
    RadioGroup,
    Stack,
    TextField,
    Typography,
} from '@mui/material';
import { useMutation, useSuspenseQuery } from '@tanstack/react-query';
import React, { useMemo } from 'react';
import { Controller, useForm, useWatch, type Control } from 'react-hook-form';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { catalogApi, catalogQueryKeys } from '~features/catalog/api/catalogApi';
import { toApiError } from '@/lib/apiError';
import { applyServerFieldErrors } from '@/lib/forms';
import {
    bookingModelOptions,
    formatLabels,
    modeLabels,
    slotPolicyOptions,
} from '../helpers/eventLabels';
import {
    EventLimits,
    eventFormFields,
    eventFormSchema,
    type EventFormValues,
} from '../helpers/eventForm';
import { timeZoneOptions } from '../helpers/eventTime';

const dateInput = { inputLabel: { shrink: true } } as const;

export const FormSection: React.FC<{ title: string; hint?: string; children: React.ReactNode }> = ({
    title,
    hint,
    children,
}) => (
    <Stack spacing={2} component='fieldset' sx={{ border: 0, p: 0, m: 0, minWidth: 0 }}>
        <Stack spacing={0.5}>
            <Typography variant='h6' component='legend' sx={{ p: 0 }}>
                {title}
            </Typography>
            {hint ? (
                <Typography variant='body2' color='text.secondary'>
                    {hint}
                </Typography>
            ) : null}
        </Stack>
        {children}
    </Stack>
);

const Section = FormSection;

const CategoryField: React.FC<{ control: Control<EventFormValues> }> = ({ control }) => {
    const { data: categories } = useSuspenseQuery({
        queryKey: catalogQueryKeys.categories,
        queryFn: catalogApi.listCategories,
        staleTime: 10 * 60_000,
    });
    return (
        <Controller
            control={control}
            name='categoryId'
            render={({ field, fieldState }) => (
                <TextField
                    {...field}
                    select
                    label='Category'
                    required
                    error={!!fieldState.error}
                    helperText={fieldState.error?.message}
                >
                    {categories.map((c) => (
                        <MenuItem key={c.id} value={c.id}>
                            {c.name}
                        </MenuItem>
                    ))}
                </TextField>
            )}
        />
    );
};

export interface EventDetailsFormProps {
    /** Starting values; when they change (e.g. after a reload), the form resets to them. */
    values: EventFormValues;
    submitLabel: string;
    /** Saves; throws (an ApiError) on failure. */
    onSubmit: (values: EventFormValues) => Promise<unknown>;
    /** Creating sets where the event happens; afterwards the location editor does. */
    showMode: boolean;
    /** Fields that can no longer change (after publishing). */
    lockedFields?: readonly (keyof EventFormValues)[];
    /** Cancelled and completed events cannot change at all. */
    readOnly?: boolean;
    /** Save only when something changed (editing). */
    requireChanges?: boolean;
    secondaryAction?: React.ReactNode;
    /** Offered when the server says someone else changed the event meanwhile. */
    onReloadLatest?: () => void;
}

/** The event's details, shared by "create" and "edit" so both validate and look the same. */
export const EventDetailsForm: React.FC<EventDetailsFormProps> = ({
    values,
    submitLabel,
    onSubmit,
    showMode,
    lockedFields = [],
    readOnly = false,
    requireChanges = false,
    secondaryAction,
    onReloadLatest,
}) => {
    const zones = useMemo(() => {
        const all = timeZoneOptions();
        return all.includes(values.timeZoneId) ? all : [values.timeZoneId, ...all];
    }, [values.timeZoneId]);

    const {
        control,
        register,
        handleSubmit,
        setError,
        formState: { errors, isDirty },
    } = useForm<EventFormValues>({
        resolver: zodResolver(eventFormSchema),
        values,
        disabled: readOnly,
    });
    const bookingModel = useWatch({ control, name: 'bookingModel' });
    const timeZoneId = useWatch({ control, name: 'timeZoneId' });
    const isLocked = (field: keyof EventFormValues): boolean =>
        readOnly || lockedFields.includes(field);
    const lockHint = (field: keyof EventFormValues): string | undefined =>
        lockedFields.includes(field) ? 'Cannot change after publishing.' : undefined;

    const save = useMutation({
        mutationFn: (v: EventFormValues) => onSubmit(v),
        onError: (error) => {
            applyServerFieldErrors(toApiError(error), setError, eventFormFields);
        },
    });

    const apiError = save.error ? toApiError(save.error) : null;
    const isStale = apiError?.code === 'STALE_VERSION';
    const generalError =
        apiError && !isStale && Object.keys(apiError.fieldErrors).length === 0 ? save.error : null;
    const lockedError = apiError?.code === 'EVENT_FIELD_LOCKED' ? apiError : null;

    return (
        <Stack
            spacing={4}
            component='form'
            noValidate
            aria-label='Event details'
            onSubmit={handleSubmit((v) => save.mutate(v))}
        >
            {isStale ? (
                <Alert
                    severity='warning'
                    action={
                        onReloadLatest ? (
                            <Button
                                color='inherit'
                                size='small'
                                onClick={() => {
                                    save.reset();
                                    onReloadLatest();
                                }}
                            >
                                Load latest
                            </Button>
                        ) : undefined
                    }
                >
                    This event was changed elsewhere (perhaps in another tab) since you opened it.
                    Load the latest version, then make your change again.
                </Alert>
            ) : null}
            <ApiErrorAlert
                error={lockedError ? null : generalError}
                title='The event could not be saved.'
            />
            {lockedError ? <ApiErrorAlert error={lockedError} /> : null}

            <Section title='Basics'>
                <TextField
                    {...register('title')}
                    label='Title'
                    required
                    error={!!errors.title}
                    helperText={errors.title?.message}
                    slotProps={{ htmlInput: { maxLength: EventLimits.titleMax } }}
                />
                <TextField
                    {...register('summary')}
                    label='Short summary (optional)'
                    error={!!errors.summary}
                    helperText={
                        errors.summary?.message ?? 'One or two sentences for event listings.'
                    }
                    slotProps={{ htmlInput: { maxLength: EventLimits.summaryMax } }}
                />
                <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                    <QueryErrorBoundary fallbackTitle='Could not load categories.'>
                        <SuspenseLoader minHeight={56} label='Loading categories'>
                            <Stack sx={{ flex: 1 }}>
                                <CategoryField control={control} />
                            </Stack>
                        </SuspenseLoader>
                    </QueryErrorBoundary>
                    <Controller
                        control={control}
                        name='format'
                        render={({ field, fieldState }) => (
                            <TextField
                                {...field}
                                select
                                label='Format'
                                required
                                sx={{ flex: 1 }}
                                error={!!fieldState.error}
                                helperText={fieldState.error?.message}
                            >
                                {Object.entries(formatLabels).map(([value, label]) => (
                                    <MenuItem key={value} value={value}>
                                        {label}
                                    </MenuItem>
                                ))}
                            </TextField>
                        )}
                    />
                </Stack>
                <TextField
                    {...register('description')}
                    label='Description (optional)'
                    multiline
                    minRows={4}
                    error={!!errors.description}
                    helperText={errors.description?.message}
                    slotProps={{ htmlInput: { maxLength: EventLimits.descriptionMax } }}
                />
            </Section>

            <Section
                title='When'
                hint='Enter times as they will be on the clock where the event happens.'
            >
                <Controller
                    control={control}
                    name='timeZoneId'
                    render={({ field, fieldState }) => (
                        <Autocomplete
                            options={zones}
                            disabled={isLocked('timeZoneId')}
                            value={field.value || null}
                            onChange={(_, value) => field.onChange(value ?? '')}
                            onBlur={field.onBlur}
                            autoHighlight
                            renderInput={(params) => (
                                <TextField
                                    {...params}
                                    inputRef={field.ref}
                                    label='Time zone'
                                    required
                                    error={!!fieldState.error}
                                    helperText={fieldState.error?.message ?? lockHint('timeZoneId')}
                                />
                            )}
                        />
                    )}
                />
                <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                    <TextField
                        {...register('startsAtLocal')}
                        type='datetime-local'
                        label='Starts'
                        required
                        fullWidth
                        slotProps={dateInput}
                        error={!!errors.startsAtLocal}
                        helperText={errors.startsAtLocal?.message ?? timeZoneId}
                    />
                    <TextField
                        {...register('endsAtLocal')}
                        type='datetime-local'
                        label='Ends'
                        required
                        fullWidth
                        slotProps={dateInput}
                        error={!!errors.endsAtLocal}
                        helperText={errors.endsAtLocal?.message ?? timeZoneId}
                    />
                </Stack>
            </Section>

            {showMode ? (
                <Section title='Where'>
                    <Controller
                        control={control}
                        name='mode'
                        render={({ field }) => (
                            <FormControl>
                                <FormLabel id='mode-label'>The event happens</FormLabel>
                                <RadioGroup {...field} row aria-labelledby='mode-label'>
                                    {Object.entries(modeLabels).map(([value, label]) => (
                                        <FormControlLabel
                                            key={value}
                                            value={value}
                                            control={<Radio />}
                                            label={label}
                                        />
                                    ))}
                                </RadioGroup>
                                <FormHelperText>
                                    You add the venue or join link after saving the draft.
                                </FormHelperText>
                            </FormControl>
                        )}
                    />
                </Section>
            ) : null}

            <Section
                title='Booking'
                hint='How attendees book cannot change once the event has been published.'
            >
                <Controller
                    control={control}
                    name='bookingModel'
                    render={({ field }) => (
                        <FormControl disabled={isLocked('bookingModel')}>
                            <FormLabel id='booking-model-label'>Attendees book</FormLabel>
                            <RadioGroup {...field} aria-labelledby='booking-model-label'>
                                {bookingModelOptions.map((o) => (
                                    <FormControlLabel
                                        key={o.value}
                                        value={o.value}
                                        control={<Radio />}
                                        label={
                                            <span>
                                                {o.label}
                                                <Typography
                                                    component='span'
                                                    variant='body2'
                                                    color='text.secondary'
                                                    sx={{ display: 'block' }}
                                                >
                                                    {o.hint}
                                                </Typography>
                                            </span>
                                        }
                                        sx={{
                                            alignItems: 'flex-start',
                                            mb: 1,
                                            '& .MuiRadio-root': { pt: 0.25 },
                                        }}
                                    />
                                ))}
                            </RadioGroup>
                        </FormControl>
                    )}
                />
                {bookingModel !== 'TicketsOnly' ? (
                    <Controller
                        control={control}
                        name='slotCapacityPolicy'
                        render={({ field }) => (
                            <FormControl>
                                <FormLabel id='slot-policy-label'>Time slot places</FormLabel>
                                <RadioGroup {...field} aria-labelledby='slot-policy-label'>
                                    {slotPolicyOptions.map((o) => (
                                        <FormControlLabel
                                            key={o.value}
                                            value={o.value}
                                            control={<Radio />}
                                            label={
                                                <span>
                                                    {o.label}
                                                    <Typography
                                                        component='span'
                                                        variant='body2'
                                                        color='text.secondary'
                                                        sx={{ display: 'block' }}
                                                    >
                                                        {o.hint}
                                                    </Typography>
                                                </span>
                                            }
                                            sx={{
                                                alignItems: 'flex-start',
                                                mb: 1,
                                                '& .MuiRadio-root': { pt: 0.25 },
                                            }}
                                        />
                                    ))}
                                </RadioGroup>
                            </FormControl>
                        )}
                    />
                ) : null}
                <TextField
                    {...register('capacity')}
                    label='Overall capacity (optional)'
                    inputMode='numeric'
                    sx={{ maxWidth: 320 }}
                    error={!!errors.capacity}
                    helperText={
                        errors.capacity?.message ??
                        'The most attendees the event can take. Leave empty for no overall limit.'
                    }
                />
                <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                    <TextField
                        {...register('bookingOpensAtLocal')}
                        type='datetime-local'
                        label='Booking opens (optional)'
                        fullWidth
                        slotProps={dateInput}
                        error={!!errors.bookingOpensAtLocal}
                        helperText={
                            errors.bookingOpensAtLocal?.message ?? 'Empty: when you publish.'
                        }
                    />
                    <TextField
                        {...register('bookingClosesAtLocal')}
                        type='datetime-local'
                        label='Booking closes (optional)'
                        fullWidth
                        slotProps={dateInput}
                        error={!!errors.bookingClosesAtLocal}
                        helperText={
                            errors.bookingClosesAtLocal?.message ?? 'Empty: when the event starts.'
                        }
                    />
                </Stack>
            </Section>

            {readOnly ? null : (
                <Stack direction='row' spacing={1.5}>
                    <Button
                        type='submit'
                        variant='contained'
                        disabled={save.isPending || (requireChanges && !isDirty)}
                    >
                        {save.isPending ? 'Saving…' : submitLabel}
                    </Button>
                    {secondaryAction}
                </Stack>
            )}
        </Stack>
    );
};

export default EventDetailsForm;
