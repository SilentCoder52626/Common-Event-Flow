import { zodResolver } from '@hookform/resolvers/zod';
import {
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogTitle,
    InputAdornment,
    MenuItem,
    Stack,
    TextField,
    Typography,
} from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import React, { useMemo } from 'react';
import { Controller, useForm, useWatch } from 'react-hook-form';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import type { Currency } from '~features/catalog/types';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { applyServerFieldErrors } from '@/lib/forms';
import { organizerEventKeys } from '../api/organizerEventsApi';
import { slotKeys, slotsApi } from '../api/slotsApi';
import {
    emptySlotForm,
    SlotLimits,
    slotFormFields,
    slotFormSchema,
    slotFromType,
    slotRulesFor,
    toSlotRequest,
    type SlotFormValues,
} from '../helpers/slotForm';
import type { EventSlot, OrganizerEvent } from '../types';
import { StaleVersionAlert } from './StaleVersionAlert';

const dateInput = { inputLabel: { shrink: true } } as const;

interface SlotFormDialogProps {
    event: OrganizerEvent;
    slot: EventSlot | null;
    currencies: Currency[];
    /** The currency the event's other slots already use (slot-only events share one). */
    eventCurrency: string | null;
    onClose: () => void;
}

/** Add or edit one time slot. */
export const SlotFormDialog: React.FC<SlotFormDialogProps> = ({
    event,
    slot,
    currencies,
    eventCurrency,
    onClose,
}) => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const held = slot ? slot.inventory.reserved + slot.inventory.confirmed : 0;
    const rules = useMemo(() => {
        const map = new Map(currencies.map((c) => [c.code, c.decimals]));
        return slotRulesFor(event, (code) => map.get(code) ?? 2, held);
    }, [event, currencies, held]);
    const values = useMemo(
        () =>
            slot
                ? slotFromType(slot)
                : emptySlotForm(event, eventCurrency ?? currencies[0]?.code ?? null),
        [slot, event, eventCurrency, currencies],
    );

    const {
        control,
        register,
        handleSubmit,
        setError,
        formState: { errors },
    } = useForm<SlotFormValues>({ resolver: zodResolver(slotFormSchema(rules)), values });
    const currency = useWatch({ control, name: 'currencyCode' });

    const save = useMutation({
        mutationFn: (v: SlotFormValues) =>
            slot
                ? slotsApi.update(event.id, slot.id, toSlotRequest(v, rules.priced), slot.version)
                : slotsApi.create(event.id, toSlotRequest(v, rules.priced)),
        onSuccess: async (saved) => {
            await Promise.all([
                queryClient.invalidateQueries({ queryKey: slotKeys.list(event.id) }),
                queryClient.invalidateQueries({
                    queryKey: organizerEventKeys.detail(event.id),
                    exact: true,
                }),
            ]);
            showSuccess(slot ? `“${saved.name}” saved.` : `“${saved.name}” added.`);
            onClose();
        },
        onError: (error) => {
            applyServerFieldErrors(toApiError(error), setError, slotFormFields);
        },
    });
    const apiError = save.error ? toApiError(save.error) : null;
    const stale = apiError?.code === 'STALE_VERSION';
    const generalError =
        apiError && !stale && Object.keys(apiError.fieldErrors).length === 0 ? save.error : null;
    const currencyLocked = eventCurrency !== null || !!event.publishedAtUtc;
    const err = (name: keyof SlotFormValues) => errors[name]?.message;

    return (
        <Dialog open onClose={onClose} fullWidth maxWidth='sm' aria-labelledby='slot-dialog-title'>
            <Stack component='form' noValidate onSubmit={handleSubmit((v) => save.mutate(v))}>
                <DialogTitle id='slot-dialog-title'>
                    {slot ? `Edit “${slot.name}”` : 'Add a time slot'}
                </DialogTitle>
                <DialogContent>
                    <Stack spacing={2.5} sx={{ pt: 1 }}>
                        {stale ? (
                            <StaleVersionAlert
                                what='slot'
                                onLoadLatest={() => {
                                    save.reset();
                                    void queryClient.invalidateQueries({
                                        queryKey: slotKeys.list(event.id),
                                    });
                                }}
                            />
                        ) : null}
                        <ApiErrorAlert error={generalError} title='The slot could not be saved.' />
                        <TextField
                            {...register('name')}
                            label='Name'
                            required
                            autoFocus
                            placeholder='e.g. Workshop A, Morning session'
                            error={!!err('name')}
                            helperText={err('name')}
                            slotProps={{ htmlInput: { maxLength: SlotLimits.nameMax } }}
                        />
                        <Typography variant='body2' color='text.secondary'>
                            Within the event, in {event.timeZoneId}.
                        </Typography>
                        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                            <TextField
                                {...register('startsAtLocal')}
                                type='datetime-local'
                                label='Starts'
                                required
                                fullWidth
                                slotProps={dateInput}
                                error={!!err('startsAtLocal')}
                                helperText={err('startsAtLocal')}
                            />
                            <TextField
                                {...register('endsAtLocal')}
                                type='datetime-local'
                                label='Ends'
                                required
                                fullWidth
                                slotProps={dateInput}
                                error={!!err('endsAtLocal')}
                                helperText={err('endsAtLocal')}
                            />
                        </Stack>
                        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                            <TextField
                                {...register('room')}
                                label='Room (optional)'
                                fullWidth
                                placeholder='e.g. Hall B'
                                error={!!err('room')}
                                helperText={err('room')}
                                slotProps={{ htmlInput: { maxLength: SlotLimits.placeMax } }}
                            />
                            <TextField
                                {...register('hostName')}
                                label='Host (optional)'
                                fullWidth
                                placeholder='e.g. trainer or speaker'
                                error={!!err('hostName')}
                                helperText={err('hostName')}
                                slotProps={{ htmlInput: { maxLength: SlotLimits.placeMax } }}
                            />
                        </Stack>
                        <TextField
                            {...register('description')}
                            label='Description (optional)'
                            multiline
                            minRows={2}
                            error={!!err('description')}
                            helperText={err('description')}
                            slotProps={{ htmlInput: { maxLength: SlotLimits.descriptionMax } }}
                        />
                        <TextField
                            {...register('capacity')}
                            label='Places'
                            required
                            inputMode='numeric'
                            sx={{ maxWidth: 280 }}
                            error={!!err('capacity')}
                            helperText={
                                err('capacity') ??
                                (held > 0
                                    ? `${held} already booked or held; it cannot go below that.`
                                    : 'How many people can book this slot.')
                            }
                        />
                        {rules.priced ? (
                            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                                <TextField
                                    {...register('price')}
                                    label='Price'
                                    required
                                    inputMode='decimal'
                                    sx={{ flex: 1 }}
                                    error={!!err('price')}
                                    helperText={err('price') ?? '0 for a free slot.'}
                                    slotProps={{
                                        input: {
                                            startAdornment: (
                                                <InputAdornment position='start'>
                                                    {currency}
                                                </InputAdornment>
                                            ),
                                        },
                                    }}
                                />
                                <Controller
                                    control={control}
                                    name='currencyCode'
                                    render={({ field, fieldState }) => (
                                        <TextField
                                            {...field}
                                            select
                                            label='Currency'
                                            disabled={currencyLocked}
                                            sx={{ minWidth: 140 }}
                                            error={!!fieldState.error}
                                            helperText={
                                                fieldState.error?.message ??
                                                (currencyLocked
                                                    ? 'One currency per event.'
                                                    : undefined)
                                            }
                                        >
                                            {[
                                                ...new Set([
                                                    field.value,
                                                    ...currencies.map((c) => c.code),
                                                ]),
                                            ]
                                                .filter(Boolean)
                                                .map((code) => (
                                                    <MenuItem key={code} value={code}>
                                                        {code}
                                                    </MenuItem>
                                                ))}
                                        </TextField>
                                    )}
                                />
                            </Stack>
                        ) : (
                            <Typography variant='body2' color='text.secondary'>
                                The price comes from the ticket attendees choose.
                            </Typography>
                        )}
                        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                            <TextField
                                {...register('minPerOrder')}
                                label='Minimum per order (optional)'
                                inputMode='numeric'
                                fullWidth
                                error={!!err('minPerOrder')}
                                helperText={err('minPerOrder') ?? 'Empty: 1.'}
                            />
                            <TextField
                                {...register('maxPerOrder')}
                                label='Maximum per order (optional)'
                                inputMode='numeric'
                                fullWidth
                                error={!!err('maxPerOrder')}
                                helperText={err('maxPerOrder') ?? 'Empty: up to 10.'}
                            />
                        </Stack>
                        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                            <TextField
                                {...register('salesStartAtLocal')}
                                type='datetime-local'
                                label='Bookable from (optional)'
                                fullWidth
                                slotProps={dateInput}
                                error={!!err('salesStartAtLocal')}
                                helperText={
                                    err('salesStartAtLocal') ?? 'Empty: the event’s booking window.'
                                }
                            />
                            <TextField
                                {...register('salesEndAtLocal')}
                                type='datetime-local'
                                label='Bookable until (optional)'
                                fullWidth
                                slotProps={dateInput}
                                error={!!err('salesEndAtLocal')}
                                helperText={
                                    err('salesEndAtLocal') ?? 'Empty: until the slot starts.'
                                }
                            />
                        </Stack>
                        <Controller
                            control={control}
                            name='status'
                            render={({ field }) => (
                                <TextField
                                    {...field}
                                    select
                                    label='Status'
                                    sx={{ maxWidth: 280 }}
                                    helperText={
                                        field.value === 'Open'
                                            ? 'Takes bookings.'
                                            : 'No new bookings; existing ones stay valid.'
                                    }
                                >
                                    <MenuItem value='Open'>Open</MenuItem>
                                    <MenuItem value='Closed'>Closed</MenuItem>
                                </TextField>
                            )}
                        />
                    </Stack>
                </DialogContent>
                <DialogActions>
                    <Button onClick={onClose} disabled={save.isPending}>
                        Cancel
                    </Button>
                    <Button type='submit' variant='contained' disabled={save.isPending}>
                        {save.isPending ? 'Saving…' : slot ? 'Save slot' : 'Add slot'}
                    </Button>
                </DialogActions>
            </Stack>
        </Dialog>
    );
};

export default SlotFormDialog;
