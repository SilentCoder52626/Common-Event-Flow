import { z } from 'zod';
import type { EventSlot, OrganizerEvent, SlotRequest } from '../types';
import { fitsDecimals } from './money';

/** Limits mirrored from the backend (EventSlot, InventoryValidation). */
export const SlotLimits = {
    nameMin: 2,
    nameMax: 80,
    descriptionMax: 500,
    placeMax: 120,
    capacityMax: 100_000,
    perOrderMax: 100,
    priceMax: 10_000_000,
    reasonMin: 10,
    reasonMax: 500,
} as const;

const wholeNumber = /^\d+$/;
const optionalWhole = (message: string) =>
    z
        .string()
        .trim()
        .refine(
            (v) =>
                v === '' ||
                (wholeNumber.test(v) && Number(v) >= 1 && Number(v) <= SlotLimits.perOrderMax),
            message,
        );
const text = (max: number) => z.string().trim().max(max, `At most ${max} characters`);
/** "2027-03-20T18:00:00+05:45" → "2027-03-20T18:00" (event-zone wall clock, comparable as text). */
const wallClock = (local: string | null | undefined): string => (local ? local.slice(0, 16) : '');

export interface SlotRulesContext {
    /** Slot-only events price each slot; with tickets, the ticket sets the price. */
    priced: boolean;
    eventStartsLocal: string;
    eventEndsLocal: string;
    decimalsOf: (currency: string) => number;
    /** Places already booked or held in this slot (editing). */
    held: number;
}

/** Rules for one slot, given the event it belongs to. */
export const slotFormSchema = (ctx: SlotRulesContext) =>
    z
        .object({
            name: z
                .string()
                .trim()
                .min(SlotLimits.nameMin, `At least ${SlotLimits.nameMin} characters`)
                .max(SlotLimits.nameMax, `At most ${SlotLimits.nameMax} characters`),
            description: text(SlotLimits.descriptionMax),
            room: text(SlotLimits.placeMax),
            hostName: text(SlotLimits.placeMax),
            startsAtLocal: z.string().min(1, 'Choose when the slot starts'),
            endsAtLocal: z.string().min(1, 'Choose when the slot ends'),
            capacity: z
                .string()
                .trim()
                .refine(
                    (v) =>
                        wholeNumber.test(v) &&
                        Number(v) >= 1 &&
                        Number(v) <= SlotLimits.capacityMax,
                    `A whole number from 1 to ${SlotLimits.capacityMax.toLocaleString()}`,
                ),
            price: z.string().trim(),
            currencyCode: z.string(),
            minPerOrder: optionalWhole(`1 to ${SlotLimits.perOrderMax}, or empty for 1`),
            maxPerOrder: optionalWhole(`1 to ${SlotLimits.perOrderMax}, or empty`),
            salesStartAtLocal: z.string(),
            salesEndAtLocal: z.string(),
            status: z.enum(['Open', 'Closed']),
        })
        .superRefine((v, ctx2) => {
            const add = (path: string, message: string): void => {
                ctx2.addIssue({ code: 'custom', path: [path], message });
            };
            const start = wallClock(v.startsAtLocal);
            const end = wallClock(v.endsAtLocal);
            if (start && end) {
                if (end <= start) add('endsAtLocal', 'Must be after the start');
                if (start < ctx.eventStartsLocal || end > ctx.eventEndsLocal) {
                    add('startsAtLocal', 'The slot must fall within the event’s start and end');
                }
            }
            if (ctx.priced) {
                if (
                    v.price === '' ||
                    !/^\d+(\.\d+)?$/.test(v.price) ||
                    Number(v.price) > SlotLimits.priceMax
                ) {
                    add('price', `From 0 (free) to ${SlotLimits.priceMax.toLocaleString()}`);
                } else if (
                    v.currencyCode &&
                    !fitsDecimals(v.price, ctx.decimalsOf(v.currencyCode))
                ) {
                    const d = ctx.decimalsOf(v.currencyCode);
                    add(
                        'price',
                        d === 0
                            ? `${v.currencyCode} has no decimal places`
                            : `At most ${d} decimal places`,
                    );
                }
                if (!v.currencyCode) add('currencyCode', 'Choose a currency');
            }
            const capacity = Number(v.capacity);
            if (wholeNumber.test(v.capacity) && capacity < ctx.held) {
                add(
                    'capacity',
                    `At least ${ctx.held}: that many places are already booked or held`,
                );
            }
            const min = v.minPerOrder === '' ? 1 : Number(v.minPerOrder);
            if (v.maxPerOrder !== '' && wholeNumber.test(v.maxPerOrder)) {
                const max = Number(v.maxPerOrder);
                if (max < min) add('maxPerOrder', 'Cannot be less than the minimum');
                else if (wholeNumber.test(v.capacity) && max > capacity)
                    add('maxPerOrder', 'Cannot exceed the slot’s capacity');
            }
            const salesStart = wallClock(v.salesStartAtLocal);
            const salesEnd = wallClock(v.salesEndAtLocal);
            if (salesStart && salesEnd && salesEnd <= salesStart)
                add('salesEndAtLocal', 'Must be after sales start');
            if (salesEnd && end && salesEnd > end)
                add('salesEndAtLocal', 'Sales cannot continue after the slot ends');
        });

export type SlotFormValues = z.infer<ReturnType<typeof slotFormSchema>>;

export const slotFormFields = [
    'name',
    'description',
    'room',
    'hostName',
    'startsAtLocal',
    'endsAtLocal',
    'capacity',
    'price',
    'currencyCode',
    'minPerOrder',
    'maxPerOrder',
    'salesStartAtLocal',
    'salesEndAtLocal',
    'status',
] as const satisfies readonly (keyof SlotFormValues)[];

export const slotRulesFor = (
    event: OrganizerEvent,
    decimalsOf: (currency: string) => number,
    held = 0,
): SlotRulesContext => ({
    priced: event.bookingModel === 'SlotsOnly',
    eventStartsLocal: wallClock(event.startsAt.local),
    eventEndsLocal: wallClock(event.endsAt.local),
    decimalsOf,
    held,
});

/** A new slot starts at the event's start, one hour long (clipped to the event). */
export function emptySlotForm(event: OrganizerEvent, currencyCode: string | null): SlotFormValues {
    const start = wallClock(event.startsAt.local);
    const plusHour = new Date(Date.parse(`${start}:00Z`) + 3_600_000).toISOString().slice(0, 16);
    const eventEnd = wallClock(event.endsAt.local);
    return {
        name: '',
        description: '',
        room: '',
        hostName: '',
        startsAtLocal: start,
        endsAtLocal: plusHour < eventEnd ? plusHour : eventEnd,
        capacity: '',
        price: '',
        currencyCode: event.bookingModel === 'SlotsOnly' ? (currencyCode ?? 'NPR') : '',
        minPerOrder: '',
        maxPerOrder: '',
        salesStartAtLocal: '',
        salesEndAtLocal: '',
        status: 'Open',
    };
}

export function slotFromType(s: EventSlot): SlotFormValues {
    return {
        name: s.name,
        description: s.description ?? '',
        room: s.room ?? '',
        hostName: s.hostName ?? '',
        startsAtLocal: wallClock(s.startsAt.local),
        endsAtLocal: wallClock(s.endsAt.local),
        capacity: String(s.capacity),
        price: s.price === null ? '' : String(s.price),
        currencyCode: s.currencyCode ?? '',
        minPerOrder: String(s.minPerOrder),
        maxPerOrder: String(s.maxPerOrder),
        salesStartAtLocal: wallClock(s.salesStartAt?.local),
        salesEndAtLocal: wallClock(s.salesEndAt?.local),
        status: s.status === 'Closed' ? 'Closed' : 'Open',
    };
}

const orNull = (v: string): string | null => (v.trim() === '' ? null : v.trim());
const numberOrNull = (v: string): number | null => (v.trim() === '' ? null : Number(v));

/** Price and currency only for slot-only events: the server refuses them when tickets set the price. */
export function toSlotRequest(v: SlotFormValues, priced: boolean): SlotRequest {
    return {
        name: v.name.trim(),
        description: orNull(v.description),
        room: orNull(v.room),
        hostName: orNull(v.hostName),
        startsAtLocal: v.startsAtLocal,
        endsAtLocal: v.endsAtLocal,
        capacity: Number(v.capacity),
        price: priced ? Number(v.price) : null,
        currencyCode: priced ? v.currencyCode : null,
        minPerOrder: numberOrNull(v.minPerOrder),
        maxPerOrder: numberOrNull(v.maxPerOrder),
        salesStartAtLocal: orNull(v.salesStartAtLocal),
        salesEndAtLocal: orNull(v.salesEndAtLocal),
        status: v.status,
    };
}
