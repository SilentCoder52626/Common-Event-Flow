import {
    Alert,
    Box,
    Button,
    Divider,
    FormControl,
    FormControlLabel,
    FormLabel,
    Radio,
    RadioGroup,
    Skeleton,
    Stack,
    Typography,
} from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useNavigate } from '@tanstack/react-router';
import React, { useMemo, useState } from 'react';
import { toApiError } from '@/lib/apiError';
import { placesText } from '~features/events/helpers/eventDisplay';
import { saleStateLabels } from '~features/events/helpers/saleStates';
import type { EventAvailability, PublicEvent } from '~features/events/types';
import { formatEventTimeRange } from '~features/organizer/helpers/eventTime';
import { formatMoney } from '~features/organizer/helpers/money';
import { bookingKeys, bookingsApi } from '../api/bookingsApi';
import { placesLabel } from '../helpers/bookingLabels';
import { encodeLines, lineKey, placesIn, quantityBounds, stepQuantity } from '../helpers/selection';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import type { SelectedLine } from '../types';
import { QuantityStepper } from './QuantityStepper';

type Ticket = EventAvailability['tickets'][number];
type Slot = EventAvailability['slots'][number];

const priceOf = (price: number | null, currency: string | null): string =>
    price === null || currency === null ? '' : price === 0 ? 'Free' : formatMoney(price, currency);

/** "12 left", or why it cannot be booked. */
const stateText = (option: Ticket | Slot): string =>
    option.saleState === 'OnSale'
        ? (placesText(option.placesLeft) ?? 'Available')
        : saleStateLabels[option.saleState];

/** Radio choices drawn as tiles: the whole tile is the target, and the chosen one is outlined. */
const tileSx = {
    m: 0,
    px: 1.5,
    py: 1,
    border: 1,
    borderColor: 'divider',
    borderRadius: 1.5,
    alignItems: 'flex-start',
    transition: 'border-color 150ms, background-color 150ms',
    '& .MuiRadio-root': { mt: -0.5 },
    '&:has(input:checked)': { borderColor: 'text.primary', bgcolor: 'action.hover' },
    '&:not(.Mui-disabled):hover': { borderColor: 'text.secondary' },
} as const;

const OptionRow: React.FC<{
    name: string;
    detail?: string;
    price: string;
    note: string;
    /** Places are chosen on this row: it is outlined, so the selection reads at a glance. */
    selected?: boolean;
    children: React.ReactNode;
}> = ({ name, detail, price, note, selected = false, children }) => (
    <Stack
        component='li'
        direction='row'
        spacing={2}
        alignItems='center'
        sx={{
            listStyle: 'none',
            p: 1.75,
            border: 1,
            borderColor: selected ? 'text.primary' : 'divider',
            bgcolor: selected ? 'action.hover' : 'transparent',
            borderRadius: 1.5,
            transition: 'border-color 150ms, background-color 150ms',
        }}
    >
        <Box sx={{ flex: 1, minWidth: 0 }}>
            <Typography sx={{ fontWeight: 600 }}>{name}</Typography>
            {detail ? (
                <Typography variant='body2' color='text.secondary'>
                    {detail}
                </Typography>
            ) : null}
            <Stack direction='row' spacing={1.5} flexWrap='wrap' useFlexGap>
                {price ? (
                    <Typography variant='body2' sx={{ fontWeight: 600 }}>
                        {price}
                    </Typography>
                ) : null}
                <Typography variant='body2' color='text.secondary'>
                    {note}
                </Typography>
            </Stack>
        </Box>
        {children}
    </Stack>
);

/** The order total from the server, or why it cannot be priced. */
const Total: React.FC<{ eventId: string; lines: SelectedLine[] }> = ({ eventId, lines }) => {
    const settled = useDebouncedValue(lines);
    const quote = useQuery({
        queryKey: bookingKeys.quote(eventId, settled),
        queryFn: () => bookingsApi.quote(eventId, settled),
        enabled: settled.length > 0,
        placeholderData: keepPreviousData,
        staleTime: 30_000,
    });
    if (lines.length === 0) {
        return (
            <Typography variant='body2' color='text.secondary'>
                Choose how many places you need.
            </Typography>
        );
    }
    if (quote.error) {
        return (
            <Alert severity='warning' role='status'>
                {toApiError(quote.error).message}
            </Alert>
        );
    }
    const q = quote.data;
    return (
        <Stack spacing={0.5} aria-busy={quote.isFetching} aria-live='polite'>
            {q && (q.feeAmount > 0 || q.taxAmount > 0) ? (
                <Typography variant='body2' color='text.secondary'>
                    Includes{' '}
                    {[
                        q.feeAmount > 0 ? `${formatMoney(q.feeAmount, q.currencyCode)} fee` : null,
                        q.taxAmount > 0 ? `${formatMoney(q.taxAmount, q.currencyCode)} tax` : null,
                    ]
                        .filter(Boolean)
                        .join(' and ')}
                </Typography>
            ) : null}
            <Stack direction='row' justifyContent='space-between' alignItems='baseline'>
                <Typography>{placesLabel(placesIn(lines))}</Typography>
                {q ? (
                    <Typography
                        component='p'
                        sx={{
                            fontVariantNumeric: 'tabular-nums',
                            fontSize: '1.375rem',
                            fontWeight: 700,
                            letterSpacing: '-0.01em',
                        }}
                    >
                        {q.totalAmount === 0 ? 'Free' : formatMoney(q.totalAmount, q.currencyCode)}
                    </Typography>
                ) : (
                    <Skeleton width={90} aria-label='Working out the total' />
                )}
            </Stack>
        </Stack>
    );
};

/**
 * Choosing what to book on the event page: how many of each ticket or slot, or a ticket with a
 * session for events that combine them. Steppers respect each option's per-order limits and the
 * places left; the total always comes from the server.
 */
export const BookingSelector: React.FC<{ event: PublicEvent; availability: EventAvailability }> = ({
    event,
    availability: a,
}) => {
    const navigate = useNavigate();
    const [quantities, setQuantities] = useState<Record<string, number>>({});
    const [ticketChoice, setTicketChoice] = useState<string>('');
    const [slotChoice, setSlotChoice] = useState<string>('');
    const combined = a.bookingModel === 'TicketsAndSlots';
    const bookable = a.isBookable;

    const lines = useMemo<SelectedLine[]>(() => {
        if (combined) {
            const quantity = quantities[lineKey(ticketChoice, slotChoice)] ?? 0;
            return ticketChoice && slotChoice && quantity > 0
                ? [{ ticketTypeId: ticketChoice, eventSlotId: slotChoice, quantity }]
                : [];
        }
        const options =
            a.bookingModel === 'SlotsOnly'
                ? a.slots.map((s) => lineKey(null, s.id))
                : a.tickets.map((t) => lineKey(t.id, null));
        return options
            .filter((key) => (quantities[key] ?? 0) > 0)
            .map((key) => {
                const [ticket = '', slot = ''] = key.split('.');
                return {
                    ticketTypeId: ticket || null,
                    eventSlotId: slot || null,
                    quantity: quantities[key] ?? 0,
                };
            });
    }, [a, combined, quantities, slotChoice, ticketChoice]);

    // The event's own limit is shared by every line.
    const total = placesIn(lines);
    const eventRoom = a.placesLeft === null ? Number.POSITIVE_INFINITY : a.placesLeft - total;

    const step = (
        key: string,
        option: { minPerOrder: number; maxPerOrder: number; placesLeft: number | null },
        delta: 1 | -1,
    ): void => {
        setQuantities((current) => {
            const now = current[key] ?? 0;
            const bounds = quantityBounds(option);
            const capped = { ...bounds, max: Math.min(bounds.max, now + Math.max(0, eventRoom)) };
            return { ...current, [key]: stepQuantity(now, delta, capped) };
        });
    };

    const stepper = (
        key: string,
        name: string,
        option: Ticket | Slot,
        extraLimit?: Ticket | Slot,
    ): React.ReactNode => {
        const now = quantities[key] ?? 0;
        const limits = extraLimit
            ? {
                  minPerOrder: Math.max(option.minPerOrder, extraLimit.minPerOrder),
                  maxPerOrder: Math.min(option.maxPerOrder, extraLimit.maxPerOrder),
                  placesLeft:
                      option.placesLeft === null
                          ? extraLimit.placesLeft
                          : extraLimit.placesLeft === null
                            ? option.placesLeft
                            : Math.min(option.placesLeft, extraLimit.placesLeft),
              }
            : option;
        const onSale =
            option.saleState === 'OnSale' && (!extraLimit || extraLimit.saleState === 'OnSale');
        const bounds = quantityBounds(limits);
        return (
            <QuantityStepper
                name={name}
                value={now}
                disabled={!bookable || !onSale}
                canAdd={
                    stepQuantity(now, 1, {
                        ...bounds,
                        max: Math.min(bounds.max, now + Math.max(0, eventRoom)),
                    }) > now
                }
                onAdd={() => step(key, limits, 1)}
                onRemove={() => step(key, limits, -1)}
            />
        );
    };

    const chosenTicket = a.tickets.find((t) => t.id === ticketChoice);
    const chosenSlot = a.slots.find((s) => s.id === slotChoice);
    const slotTime = (s: Slot): string =>
        formatEventTimeRange(s.startsAt.utc, s.endsAt.utc, event.timeZoneId);

    return (
        <Stack spacing={2}>
            {combined ? (
                <Stack spacing={2}>
                    <FormControl disabled={!bookable}>
                        <FormLabel
                            id='choose-ticket'
                            sx={{ mb: 1, fontWeight: 600, color: 'text.primary' }}
                        >
                            Ticket
                        </FormLabel>
                        <RadioGroup
                            aria-labelledby='choose-ticket'
                            sx={{ gap: 1 }}
                            value={ticketChoice}
                            onChange={(_, v) => setTicketChoice(v)}
                        >
                            {a.tickets.map((t) => (
                                <FormControlLabel
                                    key={t.id}
                                    value={t.id}
                                    disabled={t.saleState !== 'OnSale'}
                                    control={<Radio size='small' />}
                                    sx={tileSx}
                                    label={`${t.name}, ${t.isFree ? 'Free' : formatMoney(t.price, t.currencyCode)} (${stateText(t).toLowerCase()})`}
                                />
                            ))}
                        </RadioGroup>
                    </FormControl>
                    <FormControl disabled={!bookable}>
                        <FormLabel
                            id='choose-session'
                            sx={{ mb: 1, fontWeight: 600, color: 'text.primary' }}
                        >
                            Session
                        </FormLabel>
                        <RadioGroup
                            aria-labelledby='choose-session'
                            sx={{ gap: 1 }}
                            value={slotChoice}
                            onChange={(_, v) => setSlotChoice(v)}
                        >
                            {a.slots.map((s) => (
                                <FormControlLabel
                                    key={s.id}
                                    value={s.id}
                                    disabled={s.saleState !== 'OnSale'}
                                    control={<Radio size='small' />}
                                    sx={tileSx}
                                    label={`${s.name}, ${slotTime(s)} (${stateText(s).toLowerCase()})`}
                                />
                            ))}
                        </RadioGroup>
                    </FormControl>
                    {chosenTicket && chosenSlot ? (
                        <Stack direction='row' justifyContent='space-between' alignItems='center'>
                            <Typography>Places</Typography>
                            {stepper(
                                lineKey(chosenTicket.id, chosenSlot.id),
                                'places',
                                chosenTicket,
                                chosenSlot,
                            )}
                        </Stack>
                    ) : null}
                </Stack>
            ) : (
                <Box
                    component='ul'
                    aria-label={a.bookingModel === 'SlotsOnly' ? 'Time slots' : 'Tickets'}
                    sx={{ p: 0, m: 0, display: 'grid', gap: 1 }}
                >
                    {a.bookingModel === 'SlotsOnly'
                        ? a.slots.map((s) => (
                              <OptionRow
                                  key={s.id}
                                  name={s.name}
                                  detail={`${slotTime(s)}${s.room ? `, ${s.room}` : ''}`}
                                  price={priceOf(s.price, s.currencyCode)}
                                  note={stateText(s)}
                                  selected={(quantities[lineKey(null, s.id)] ?? 0) > 0}
                              >
                                  {stepper(lineKey(null, s.id), s.name, s)}
                              </OptionRow>
                          ))
                        : a.tickets.map((t) => (
                              <OptionRow
                                  key={t.id}
                                  name={t.name}
                                  detail={t.description ?? undefined}
                                  price={t.isFree ? 'Free' : formatMoney(t.price, t.currencyCode)}
                                  note={stateText(t)}
                                  selected={(quantities[lineKey(t.id, null)] ?? 0) > 0}
                              >
                                  {stepper(lineKey(t.id, null), t.name, t)}
                              </OptionRow>
                          ))}
                </Box>
            )}

            {bookable ? (
                <>
                    <Divider sx={{ borderStyle: 'dashed' }} />
                    <Total eventId={event.id} lines={lines} />
                    <Button
                        variant='contained'
                        size='large'
                        disabled={lines.length === 0}
                        onClick={() =>
                            void navigate({
                                to: '/checkout/$slug',
                                params: { slug: event.slug },
                                search: { lines: encodeLines(lines) },
                            })
                        }
                    >
                        Continue
                    </Button>
                </>
            ) : null}
        </Stack>
    );
};

export default BookingSelector;
