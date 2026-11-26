import { zodResolver } from '@hookform/resolvers/zod';
import {
    Alert,
    Button,
    Checkbox,
    Dialog,
    DialogActions,
    DialogContent,
    DialogTitle,
    FormControlLabel,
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
import { ticketKeys, ticketsApi } from '../api/ticketsApi';
import {
    emptyTicketForm,
    TicketLimits,
    ticketFormFields,
    ticketFormSchema,
    ticketFromType,
    ticketStatusOptions,
    toTicketRequest,
    type TicketFormValues,
} from '../helpers/ticketForm';
import type { OrganizerEvent, TicketType } from '../types';

const dateInput = { inputLabel: { shrink: true } } as const;

interface TicketFormDialogProps {
    event: OrganizerEvent;
    /** The ticket to edit; absent to add a new one. */
    ticket: TicketType | null;
    currencies: Currency[];
    /** The currency the event's other tickets already use; all tickets of an event share one. */
    eventCurrency: string | null;
    onClose: () => void;
}

/** Add or edit one ticket type. Rendered only while open, so it always starts from fresh values. */
export const TicketFormDialog: React.FC<TicketFormDialogProps> = ({
    event,
    ticket,
    currencies,
    eventCurrency,
    onClose,
}) => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const held = ticket ? ticket.inventory.reserved + ticket.inventory.confirmed : 0;
    const decimalsOf = useMemo(() => {
        const map = new Map(currencies.map((c) => [c.code, c.decimals]));
        return (code: string): number => map.get(code) ?? 2;
    }, [currencies]);
    const values = useMemo(
        () =>
            ticket
                ? ticketFromType(ticket)
                : emptyTicketForm(eventCurrency ?? currencies[0]?.code ?? 'NPR'),
        [ticket, eventCurrency, currencies],
    );

    const {
        control,
        register,
        handleSubmit,
        setError,
        setValue,
        formState: { errors },
    } = useForm<TicketFormValues>({
        resolver: zodResolver(ticketFormSchema(decimalsOf, held)),
        values,
    });
    const currency = useWatch({ control, name: 'currencyCode' });
    const complimentary = useWatch({ control, name: 'isComplimentary' });

    const save = useMutation({
        mutationFn: (v: TicketFormValues) =>
            ticket
                ? ticketsApi.update(event.id, ticket.id, toTicketRequest(v), ticket.version)
                : ticketsApi.create(event.id, toTicketRequest(v)),
        onSuccess: async (saved) => {
            await Promise.all([
                queryClient.invalidateQueries({ queryKey: ticketKeys.list(event.id) }),
                // The publish checklist depends on the tickets (e.g. "add a ticket", allocations).
                queryClient.invalidateQueries({
                    queryKey: organizerEventKeys.detail(event.id),
                    exact: true,
                }),
            ]);
            showSuccess(ticket ? `“${saved.name}” saved.` : `“${saved.name}” added.`);
            onClose();
        },
        onError: (error) => {
            applyServerFieldErrors(toApiError(error), setError, ticketFormFields);
        },
    });
    const apiError = save.error ? toApiError(save.error) : null;
    const stale = apiError?.code === 'STALE_VERSION';
    const generalError =
        apiError && !stale && Object.keys(apiError.fieldErrors).length === 0 ? save.error : null;
    const currencyLocked = eventCurrency !== null || !!event.publishedAtUtc;

    return (
        <Dialog
            open
            onClose={onClose}
            fullWidth
            maxWidth='sm'
            aria-labelledby='ticket-dialog-title'
        >
            <Stack component='form' noValidate onSubmit={handleSubmit((v) => save.mutate(v))}>
                <DialogTitle id='ticket-dialog-title'>
                    {ticket ? `Edit “${ticket.name}”` : 'Add a ticket type'}
                </DialogTitle>
                <DialogContent>
                    <Stack spacing={2.5} sx={{ pt: 1 }}>
                        {stale ? (
                            <Alert
                                severity='warning'
                                action={
                                    <Button
                                        color='inherit'
                                        size='small'
                                        onClick={() => {
                                            save.reset();
                                            void queryClient.invalidateQueries({
                                                queryKey: ticketKeys.list(event.id),
                                            });
                                        }}
                                    >
                                        Load latest
                                    </Button>
                                }
                            >
                                This ticket was changed elsewhere since you opened it. Load the
                                latest version, then make your change again.
                            </Alert>
                        ) : null}
                        <ApiErrorAlert
                            error={generalError}
                            title='The ticket could not be saved.'
                        />
                        <TextField
                            {...register('name')}
                            label='Name'
                            required
                            autoFocus
                            placeholder='e.g. Early Bird, General, VIP'
                            error={!!errors.name}
                            helperText={errors.name?.message}
                            slotProps={{ htmlInput: { maxLength: TicketLimits.nameMax } }}
                        />
                        <TextField
                            {...register('description')}
                            label='Description (optional)'
                            multiline
                            minRows={2}
                            error={!!errors.description}
                            helperText={errors.description?.message ?? 'What this ticket includes.'}
                            slotProps={{ htmlInput: { maxLength: TicketLimits.descriptionMax } }}
                        />
                        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                            <TextField
                                {...register('price')}
                                label='Price'
                                required
                                inputMode='decimal'
                                disabled={complimentary}
                                error={!!errors.price}
                                helperText={errors.price?.message ?? '0 for a free ticket.'}
                                slotProps={{
                                    input: {
                                        startAdornment: (
                                            <InputAdornment position='start'>
                                                {currency}
                                            </InputAdornment>
                                        ),
                                    },
                                }}
                                sx={{ flex: 1 }}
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
                                        error={!!fieldState.error}
                                        helperText={
                                            fieldState.error?.message ??
                                            (currencyLocked ? 'One currency per event.' : undefined)
                                        }
                                        sx={{ minWidth: 140 }}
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
                        <Controller
                            control={control}
                            name='isComplimentary'
                            render={({ field }) => (
                                <FormControlLabel
                                    control={
                                        <Checkbox
                                            checked={field.value}
                                            onChange={(e) => {
                                                field.onChange(e.target.checked);
                                                if (e.target.checked)
                                                    setValue('price', '0', {
                                                        shouldValidate: true,
                                                    });
                                            }}
                                        />
                                    }
                                    label='Complimentary (free, e.g. for speakers or press)'
                                />
                            )}
                        />
                        <TextField
                            {...register('allocatedQuantity')}
                            label='Quantity available'
                            required
                            inputMode='numeric'
                            error={!!errors.allocatedQuantity}
                            helperText={
                                errors.allocatedQuantity?.message ??
                                (held > 0
                                    ? `${held} already booked or held; it cannot go below that.`
                                    : 'How many of this ticket can be sold.')
                            }
                            sx={{ maxWidth: 280 }}
                        />
                        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                            <TextField
                                {...register('minPerOrder')}
                                label='Minimum per order (optional)'
                                inputMode='numeric'
                                fullWidth
                                error={!!errors.minPerOrder}
                                helperText={errors.minPerOrder?.message ?? 'Empty: 1.'}
                            />
                            <TextField
                                {...register('maxPerOrder')}
                                label='Maximum per order (optional)'
                                inputMode='numeric'
                                fullWidth
                                error={!!errors.maxPerOrder}
                                helperText={errors.maxPerOrder?.message ?? 'Empty: up to 10.'}
                            />
                        </Stack>
                        <Typography variant='body2' color='text.secondary'>
                            Sale dates are optional; without them the event’s booking window
                            applies. Times are in {event.timeZoneId}.
                        </Typography>
                        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                            <TextField
                                {...register('salesStartAtLocal')}
                                type='datetime-local'
                                label='Sales start'
                                fullWidth
                                slotProps={dateInput}
                                error={!!errors.salesStartAtLocal}
                                helperText={errors.salesStartAtLocal?.message}
                            />
                            <TextField
                                {...register('salesEndAtLocal')}
                                type='datetime-local'
                                label='Sales end'
                                fullWidth
                                slotProps={dateInput}
                                error={!!errors.salesEndAtLocal}
                                helperText={errors.salesEndAtLocal?.message}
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
                                    helperText={
                                        ticketStatusOptions.find((o) => o.value === field.value)
                                            ?.hint
                                    }
                                    sx={{ maxWidth: 280 }}
                                >
                                    {ticketStatusOptions.map((o) => (
                                        <MenuItem key={o.value} value={o.value}>
                                            {o.label}
                                        </MenuItem>
                                    ))}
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
                        {save.isPending ? 'Saving…' : ticket ? 'Save ticket' : 'Add ticket'}
                    </Button>
                </DialogActions>
            </Stack>
        </Dialog>
    );
};

export default TicketFormDialog;
