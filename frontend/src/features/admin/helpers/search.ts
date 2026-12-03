/** Shared parsing for the admin lists' addresses: everything in the URL, so a view can be shared. */

const day = /^\d{4}-\d{2}-\d{2}$/;
const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export const textParam = (value: unknown, max = 100): string | undefined => {
    const text = typeof value === 'string' ? value.trim().slice(0, max) : '';
    return text || undefined;
};

export const pageParam = (value: unknown): number | undefined => {
    const page = Number(value);
    return Number.isInteger(page) && page > 1 && page <= 10_000 ? page : undefined;
};

export const oneOf = <T extends string>(value: unknown, allowed: readonly T[]): T | undefined =>
    allowed.includes(value as T) ? (value as T) : undefined;

export const guidParam = (value: unknown): string | undefined =>
    typeof value === 'string' && guid.test(value) ? value.toLowerCase() : undefined;

/** A real calendar day (yyyy-MM-dd); "2027-02-30" is refused, not rolled over to March. */
export const dayParam = (value: unknown): string | undefined => {
    if (typeof value !== 'string' || !day.test(value)) return undefined;
    const date = new Date(`${value}T00:00:00Z`);
    return !Number.isNaN(date.getTime()) && date.toISOString().slice(0, 10) === value
        ? value
        : undefined;
};

/** Keeps only the keys that have a value, so the address stays short. */
export const compact = <T extends object>(search: T): T =>
    Object.fromEntries(Object.entries(search).filter(([, v]) => v !== undefined && v !== '')) as T;
