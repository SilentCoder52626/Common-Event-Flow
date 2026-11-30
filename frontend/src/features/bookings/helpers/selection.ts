import type { SelectedLine } from '../types';

const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Most places one booking may hold (the server's limit). */
export const maxPlacesPerBooking = 100;

/** A line's identity: which ticket and/or slot. */
export const lineKey = (ticketTypeId: string | null, eventSlotId: string | null): string =>
    `${ticketTypeId ?? ''}.${eventSlotId ?? ''}`;

/**
 * Lines for the URL, e.g. "<ticket>..2,.<slot>.1": short, readable and safe to share, so
 * signing in on the way to checkout keeps the selection.
 */
export function encodeLines(lines: SelectedLine[]): string {
    return lines.map((l) => `${lineKey(l.ticketTypeId, l.eventSlotId)}.${l.quantity}`).join(',');
}

/** The lines in a URL value; anything malformed is dropped (the server checks everything again). */
export function decodeLines(raw: unknown): SelectedLine[] {
    if (typeof raw !== 'string' || raw.length > 2000) return [];
    const lines: SelectedLine[] = [];
    const seen = new Set<string>();
    for (const part of raw.split(',')) {
        const pieces = part.split('.');
        const [ticket = '', slot = '', quantityText = ''] = pieces;
        const quantity = Number(quantityText);
        const ok =
            pieces.length === 3 &&
            (ticket === '' || uuid.test(ticket)) &&
            (slot === '' || uuid.test(slot)) &&
            (ticket !== '' || slot !== '') &&
            Number.isInteger(quantity) &&
            quantity >= 1 &&
            quantity <= maxPlacesPerBooking;
        const key = lineKey(ticket || null, slot || null);
        if (ok && !seen.has(key)) {
            seen.add(key);
            lines.push({ ticketTypeId: ticket || null, eventSlotId: slot || null, quantity });
        }
    }
    return lines;
}

export interface QuantityBounds {
    /** Smallest order; choosing it is the first step up from 0. */
    min: number;
    /** Largest order: the option's maximum, or the places left if fewer. */
    max: number;
}

export function quantityBounds(option: {
    minPerOrder: number;
    maxPerOrder: number;
    placesLeft: number | null;
}): QuantityBounds {
    const max = Math.min(
        option.maxPerOrder,
        option.placesLeft ?? option.maxPerOrder,
        maxPlacesPerBooking,
    );
    return { min: option.minPerOrder, max: Math.max(0, max) };
}

/** One step of a quantity stepper: 0 ↔ the minimum, then one at a time, never past the bounds. */
export function stepQuantity(current: number, delta: 1 | -1, bounds: QuantityBounds): number {
    if (bounds.max < bounds.min) return 0; // cannot be booked
    if (delta === 1) return current === 0 ? bounds.min : Math.min(current + 1, bounds.max);
    return current <= bounds.min ? 0 : current - 1;
}

export const placesIn = (lines: SelectedLine[]): number =>
    lines.reduce((sum, l) => sum + l.quantity, 0);
