import { z } from 'zod';
import type {
    BookingModel,
    CreateEventRequest,
    EventFormat,
    EventMode,
    OrganizerEvent,
    SlotCapacityPolicy,
    UpdateEventRequest,
} from '../types';
import { daysBetween } from './eventTime';

/** Limits mirrored from the backend (Event); the server re-checks everything. */
export const EventLimits = {
    titleMin: 3,
    titleMax: 150,
    summaryMax: 280,
    descriptionMax: 10_000,
    capacityMax: 100_000,
    maxDurationDays: 60,
} as const;

const optionalText = (max: number) =>
    z.string().trim().max(max, `At most ${max.toLocaleString()} characters`);

/**
 * Form values are what the inputs hold (strings); {@link toCreateRequest} turns them into the API
 * shape. Keeping inputs as strings avoids surprising coercion while the user types.
 */
export const eventFormSchema = z
    .object({
        title: z
            .string()
            .trim()
            .min(EventLimits.titleMin, `At least ${EventLimits.titleMin} characters`)
            .max(EventLimits.titleMax, `At most ${EventLimits.titleMax} characters`),
        summary: optionalText(EventLimits.summaryMax),
        description: optionalText(EventLimits.descriptionMax),
        categoryId: z.string().min(1, 'Choose a category'),
        format: z.string().min(1, 'Choose a format'),
        mode: z.enum(['Physical', 'Online', 'Hybrid']),
        bookingModel: z.enum(['TicketsOnly', 'SlotsOnly', 'TicketsAndSlots']),
        slotCapacityPolicy: z.enum(['SharedEventCapacity', 'IndependentSessions']),
        timeZoneId: z.string().min(1, 'Choose the event’s time zone'),
        startsAtLocal: z.string().min(1, 'Choose when the event starts'),
        endsAtLocal: z.string().min(1, 'Choose when the event ends'),
        bookingOpensAtLocal: z.string(),
        bookingClosesAtLocal: z.string(),
        capacity: z
            .string()
            .trim()
            .refine(
                (v) =>
                    v === '' ||
                    (/^\d+$/.test(v) && Number(v) >= 1 && Number(v) <= EventLimits.capacityMax),
                `A whole number from 1 to ${EventLimits.capacityMax.toLocaleString()}, or empty for no limit`,
            ),
    })
    .superRefine((v, ctx) => {
        const length = daysBetween(v.startsAtLocal, v.endsAtLocal);
        if (length !== null && length <= 0) {
            ctx.addIssue({
                code: 'custom',
                path: ['endsAtLocal'],
                message: 'Must be after the start',
            });
        } else if (length !== null && length > EventLimits.maxDurationDays) {
            ctx.addIssue({
                code: 'custom',
                path: ['endsAtLocal'],
                message: `An event can last at most ${EventLimits.maxDurationDays} days`,
            });
        }
        if (v.bookingOpensAtLocal && v.bookingClosesAtLocal) {
            const window = daysBetween(v.bookingOpensAtLocal, v.bookingClosesAtLocal);
            if (window !== null && window <= 0) {
                ctx.addIssue({
                    code: 'custom',
                    path: ['bookingClosesAtLocal'],
                    message: 'Must be after booking opens',
                });
            }
        }
        if (v.bookingClosesAtLocal && v.endsAtLocal) {
            const afterEnd = daysBetween(v.endsAtLocal, v.bookingClosesAtLocal);
            if (afterEnd !== null && afterEnd > 0) {
                ctx.addIssue({
                    code: 'custom',
                    path: ['bookingClosesAtLocal'],
                    message: 'Booking cannot stay open after the event ends',
                });
            }
        }
    });

export type EventFormValues = z.infer<typeof eventFormSchema>;

/** Every field the server may report an error for, in form-field names. */
export const eventFormFields = [
    'title',
    'summary',
    'description',
    'categoryId',
    'format',
    'mode',
    'bookingModel',
    'slotCapacityPolicy',
    'timeZoneId',
    'startsAtLocal',
    'endsAtLocal',
    'bookingOpensAtLocal',
    'bookingClosesAtLocal',
    'capacity',
] as const satisfies readonly (keyof EventFormValues)[];

export const emptyEventForm = (timeZoneId: string): EventFormValues => ({
    title: '',
    summary: '',
    description: '',
    categoryId: '',
    format: '',
    mode: 'Physical',
    bookingModel: 'TicketsOnly',
    slotCapacityPolicy: 'SharedEventCapacity',
    timeZoneId,
    startsAtLocal: '',
    endsAtLocal: '',
    bookingOpensAtLocal: '',
    bookingClosesAtLocal: '',
    capacity: '',
});

const orNull = (value: string): string | null => (value.trim() === '' ? null : value.trim());

export function toCreateRequest(v: EventFormValues): CreateEventRequest {
    return {
        title: v.title.trim(),
        summary: orNull(v.summary),
        description: orNull(v.description),
        categoryId: v.categoryId,
        format: v.format as EventFormat,
        mode: v.mode as EventMode,
        timeZoneId: v.timeZoneId,
        startsAtLocal: v.startsAtLocal,
        endsAtLocal: v.endsAtLocal,
        bookingOpensAtLocal: orNull(v.bookingOpensAtLocal),
        bookingClosesAtLocal: orNull(v.bookingClosesAtLocal),
        capacity: v.capacity.trim() === '' ? null : Number(v.capacity),
        bookingModel: v.bookingModel as BookingModel,
        // The slot rule only means something when the event has slots.
        slotCapacityPolicy:
            v.bookingModel === 'TicketsOnly' ? null : (v.slotCapacityPolicy as SlotCapacityPolicy),
    };
}

/** Fields the server refuses to change once the event has been published (bookings depend on them). */
export const lockedAfterPublish = ['bookingModel', 'slotCapacityPolicy', 'timeZoneId'] as const;

/**
 * "2027-03-20T18:00:00+05:45" → "2027-03-20T18:00": the event-zone wall-clock time the server
 * already computed, in the format a datetime-local input expects.
 */
const toInputValue = (local: string | null | undefined): string =>
    local ? local.slice(0, 16) : '';

export function fromEvent(event: OrganizerEvent): EventFormValues {
    return {
        title: event.title,
        summary: event.summary ?? '',
        description: event.description ?? '',
        categoryId: event.category.id,
        format: event.format,
        mode: event.mode,
        bookingModel: event.bookingModel,
        slotCapacityPolicy: event.slotCapacityPolicy,
        timeZoneId: event.timeZoneId,
        startsAtLocal: toInputValue(event.startsAt.local),
        endsAtLocal: toInputValue(event.endsAt.local),
        bookingOpensAtLocal: toInputValue(event.bookingOpensAt?.local),
        bookingClosesAtLocal: toInputValue(event.bookingClosesAt?.local),
        capacity: event.capacity === null ? '' : String(event.capacity),
    };
}

export function toUpdateRequest(values: EventFormValues, version: string): UpdateEventRequest {
    const { mode: _mode, ...details } = toCreateRequest(values);
    return { ...details, version };
}
