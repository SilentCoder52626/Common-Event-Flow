import { z } from 'zod';
import type { TicketRequest, TicketStatus, TicketType } from '../types';
import { daysBetween } from './eventTime';
import { fitsDecimals } from './money';

/** Limits mirrored from the backend (TicketType, InventoryValidation). */
export const TicketLimits = {
    nameMin: 2,
    nameMax: 80,
    descriptionMax: 500,
    priceMax: 10_000_000,
    quantityMax: 100_000,
    perOrderMax: 100,
} as const;

export const ticketStatusOptions: { value: TicketStatus; label: string; hint: string }[] = [
    { value: 'Active', label: 'On sale', hint: 'Bookable within its sale window.' },
    { value: 'Paused', label: 'Paused', hint: 'Shown, but not bookable for now.' },
    { value: 'Hidden', label: 'Hidden', hint: 'Not shown publicly, e.g. for invited guests.' },
    { value: 'Inactive', label: 'Retired', hint: 'No longer sold; existing bookings stay valid.' },
];

const wholeNumber = /^\d+$/;
const optionalWhole = (min: number, max: number, message: string) =>
    z
        .string()
        .trim()
        .refine(
            (v) => v === '' || (wholeNumber.test(v) && Number(v) >= min && Number(v) <= max),
            message,
        );

/**
 * Builds the rules for one ticket. `decimals` comes from the chosen currency; `held` is how many
 * places bookings already hold, so the quantity cannot be cut below it.
 */
export const ticketFormSchema = (decimalsOf: (currency: string) => number, held = 0) =>
    z
        .object({
            name: z
                .string()
                .trim()
                .min(TicketLimits.nameMin, `At least ${TicketLimits.nameMin} characters`)
                .max(TicketLimits.nameMax, `At most ${TicketLimits.nameMax} characters`),
            description: z
                .string()
                .trim()
                .max(
                    TicketLimits.descriptionMax,
                    `At most ${TicketLimits.descriptionMax} characters`,
                ),
            price: z.string().trim(),
            currencyCode: z.string().min(1, 'Choose a currency'),
            allocatedQuantity: z
                .string()
                .trim()
                .refine(
                    (v) =>
                        wholeNumber.test(v) &&
                        Number(v) >= 1 &&
                        Number(v) <= TicketLimits.quantityMax,
                    `A whole number from 1 to ${TicketLimits.quantityMax.toLocaleString()}`,
                ),
            minPerOrder: optionalWhole(
                1,
                TicketLimits.perOrderMax,
                `1 to ${TicketLimits.perOrderMax}, or empty for 1`,
            ),
            maxPerOrder: optionalWhole(
                1,
                TicketLimits.perOrderMax,
                `1 to ${TicketLimits.perOrderMax}, or empty`,
            ),
            salesStartAtLocal: z.string(),
            salesEndAtLocal: z.string(),
            status: z.enum(['Active', 'Paused', 'Hidden', 'Inactive']),
            isComplimentary: z.boolean(),
        })
        .superRefine((v, ctx) => {
            const add = (path: string, message: string): void => {
                ctx.addIssue({ code: 'custom', path: [path], message });
            };
            const price = Number(v.price);
            if (v.price === '' || !/^\d+(\.\d+)?$/.test(v.price) || price > TicketLimits.priceMax) {
                add('price', `From 0 (free) to ${TicketLimits.priceMax.toLocaleString()}`);
            } else if (v.currencyCode && !fitsDecimals(v.price, decimalsOf(v.currencyCode))) {
                const d = decimalsOf(v.currencyCode);
                add(
                    'price',
                    d === 0
                        ? `${v.currencyCode} has no decimal places`
                        : `At most ${d} decimal places`,
                );
            } else if (v.isComplimentary && price !== 0) {
                add('price', 'Complimentary tickets are free: set the price to 0');
            }

            const quantity = Number(v.allocatedQuantity);
            if (wholeNumber.test(v.allocatedQuantity) && quantity < held) {
                add(
                    'allocatedQuantity',
                    `At least ${held}: that many places are already booked or held`,
                );
            }
            const min = v.minPerOrder === '' ? 1 : Number(v.minPerOrder);
            if (v.maxPerOrder !== '' && wholeNumber.test(v.maxPerOrder)) {
                const max = Number(v.maxPerOrder);
                if (max < min) add('maxPerOrder', 'Cannot be less than the minimum');
                else if (wholeNumber.test(v.allocatedQuantity) && max > quantity) {
                    add('maxPerOrder', 'Cannot exceed the quantity available');
                }
            }
            if (v.salesStartAtLocal && v.salesEndAtLocal) {
                const days = daysBetween(v.salesStartAtLocal, v.salesEndAtLocal);
                if (days !== null && days <= 0) add('salesEndAtLocal', 'Must be after sales start');
            }
        });

export type TicketFormValues = z.infer<ReturnType<typeof ticketFormSchema>>;

export const ticketFormFields = [
    'name',
    'description',
    'price',
    'currencyCode',
    'allocatedQuantity',
    'minPerOrder',
    'maxPerOrder',
    'salesStartAtLocal',
    'salesEndAtLocal',
    'status',
] as const satisfies readonly (keyof TicketFormValues)[];

export const emptyTicketForm = (currencyCode: string): TicketFormValues => ({
    name: '',
    description: '',
    price: '',
    currencyCode,
    allocatedQuantity: '',
    minPerOrder: '',
    maxPerOrder: '',
    salesStartAtLocal: '',
    salesEndAtLocal: '',
    status: 'Active',
    isComplimentary: false,
});

const toInput = (local: string | null | undefined): string => (local ? local.slice(0, 16) : '');

export function ticketFromType(t: TicketType): TicketFormValues {
    return {
        name: t.name,
        description: t.description ?? '',
        price: String(t.price),
        currencyCode: t.currencyCode,
        allocatedQuantity: String(t.allocatedQuantity),
        minPerOrder: String(t.minPerOrder),
        maxPerOrder: String(t.maxPerOrder),
        salesStartAtLocal: toInput(t.salesStartAt?.local),
        salesEndAtLocal: toInput(t.salesEndAt?.local),
        status: t.status,
        isComplimentary: t.isComplimentary,
    };
}

const orNull = (v: string): string | null => (v.trim() === '' ? null : v.trim());
const numberOrNull = (v: string): number | null => (v.trim() === '' ? null : Number(v));

export function toTicketRequest(v: TicketFormValues): TicketRequest {
    return {
        name: v.name.trim(),
        description: orNull(v.description),
        price: Number(v.price),
        currencyCode: v.currencyCode,
        allocatedQuantity: Number(v.allocatedQuantity),
        minPerOrder: numberOrNull(v.minPerOrder),
        maxPerOrder: numberOrNull(v.maxPerOrder),
        salesStartAtLocal: orNull(v.salesStartAtLocal),
        salesEndAtLocal: orNull(v.salesEndAtLocal),
        status: v.status,
        isComplimentary: v.isComplimentary,
    };
}
