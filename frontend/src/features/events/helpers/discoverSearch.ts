import type { EventMode } from '~features/organizer/types';
import type { EventSearchQuery, PriceFilter } from '../types';

/**
 * The search page's URL parameters. Kept flat and human-readable ("?mode=Online,Hybrid&from=
 * 2027-03-20") so links can be shared and the back button restores a search.
 */
export interface DiscoverSearch {
    q?: string;
    category?: string;
    city?: string;
    /** Comma-separated event modes. */
    mode?: string;
    price?: PriceFilter;
    available?: true;
    /** Calendar days (YYYY-MM-DD) in the visitor's own time zone. */
    from?: string;
    to?: string;
    page?: number;
}

export const eventModes: EventMode[] = ['Physical', 'Online', 'Hybrid'];
export const searchPageSize = 12;

const isoDay = /^\d{4}-\d{2}-\d{2}$/;

/** Text from a URL value (the router turns "?q=123" into a number). Empty means absent. */
const text = (value: unknown, max = 100): string | undefined => {
    if (typeof value !== 'string' && typeof value !== 'number') return undefined;
    const trimmed = String(value).trim().slice(0, max);
    return trimmed === '' ? undefined : trimmed;
};

const day = (value: unknown): string | undefined =>
    typeof value === 'string' && isoDay.test(value) && !Number.isNaN(Date.parse(value))
        ? value
        : undefined;

/** Unknown, malformed or default values are dropped, so every URL maps to one clean search. */
export function parseDiscoverSearch(raw: Record<string, unknown>): DiscoverSearch {
    const modes = modesOf(text(raw.mode));
    const page = Number(raw.page);
    const result: DiscoverSearch = {
        q: text(raw.q),
        category: text(raw.category)?.toLowerCase(),
        city: text(raw.city),
        mode: modes.length > 0 && modes.length < eventModes.length ? modes.join(',') : undefined,
        price: raw.price === 'free' || raw.price === 'paid' ? raw.price : undefined,
        available: raw.available === true || raw.available === 'true' ? true : undefined,
        from: day(raw.from),
        to: day(raw.to),
        page: Number.isInteger(page) && page > 1 ? page : undefined,
    };
    return Object.fromEntries(
        Object.entries(result).filter(([, v]) => v !== undefined),
    ) as DiscoverSearch;
}

/** The modes in a comma-separated value, in a fixed order, unknown names ignored. */
export function modesOf(value: string | undefined): EventMode[] {
    const wanted = new Set((value ?? '').split(',').map((m) => m.trim().toLowerCase()));
    return eventModes.filter((m) => wanted.has(m.toLowerCase()));
}

/** Local midnight of a YYYY-MM-DD day, as an ISO instant. */
const startOfDay = (value: string, addDays = 0): string => {
    const date = new Date(`${value}T00:00:00`);
    date.setDate(date.getDate() + addDays);
    return date.toISOString();
};

/**
 * The API query for a page of results. Days are the visitor's: "from" is the start of that day,
 * "to" the end of it (the API's "to" is exclusive, so the next day's midnight).
 */
export function toSearchQuery(search: DiscoverSearch): EventSearchQuery {
    return {
        q: search.q,
        category: search.category,
        city: search.city,
        mode: search.mode,
        price: search.price,
        available: search.available,
        from: search.from ? startOfDay(search.from) : undefined,
        to: search.to ? startOfDay(search.to, 1) : undefined,
        page: search.page ?? 1,
        pageSize: searchPageSize,
    };
}

/** How many filters (besides the text and the page) are set. */
export function filterCount(search: DiscoverSearch): number {
    const { q: _q, page: _page, ...filters } = search;
    return Object.values(filters).filter((v) => v !== undefined).length;
}
