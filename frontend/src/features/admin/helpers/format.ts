const instantOptions: Intl.DateTimeFormatOptions = {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
};

/** A moment in the viewer's own time, e.g. "Mar 1, 2027, 9:45 AM". Staff work across events' zones. */
export const formatInstant = (utc: string | null | undefined): string =>
    utc ? new Intl.DateTimeFormat(undefined, instantOptions).format(new Date(utc)) : '—';

/**
 * The wall-clock part of an event's local time ("2027-03-20T18:00:00+05:45" → "Mar 20, 2027,
 * 6:00 PM"), as the organizer set it, wherever the viewer is.
 */
export const formatWallClock = (local: string): string => {
    const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(local);
    if (!match) return local;
    const [, y, mo, d, h, mi] = match.map(Number) as [
        number,
        number,
        number,
        number,
        number,
        number,
    ];
    return new Intl.DateTimeFormat(undefined, { ...instantOptions, timeZone: 'UTC' }).format(
        new Date(Date.UTC(y, mo - 1, d, h, mi)),
    );
};

/** Start of a calendar day (yyyy-MM-dd) in the viewer's zone, as an ISO instant. */
export const startOfLocalDay = (day: string): string => {
    const [y, m, d] = day.split('-').map(Number) as [number, number, number];
    return new Date(y, m - 1, d).toISOString();
};

/** The day after (yyyy-MM-dd), for an inclusive "to" date sent as an exclusive bound. */
export const nextDay = (day: string): string => {
    const [y, m, d] = day.split('-').map(Number) as [number, number, number];
    const next = new Date(Date.UTC(y, m - 1, d + 1));
    return next.toISOString().slice(0, 10);
};

/** A snapshot value as one readable line. */
export const formatValue = (value: unknown): string => {
    if (value === null || value === undefined || value === '') return '—';
    if (typeof value === 'string') return value;
    if (typeof value === 'number' || typeof value === 'boolean') return String(value);
    return JSON.stringify(value);
};

/** The fields a change touched: every key in either snapshot, with both values. */
export const changedFields = (
    before: Record<string, unknown> | null,
    after: Record<string, unknown> | null,
): { field: string; before: unknown; after: unknown }[] => {
    const keys = [...new Set([...Object.keys(before ?? {}), ...Object.keys(after ?? {})])];
    return keys.map((field) => ({ field, before: before?.[field], after: after?.[field] }));
};

/** "1 account", "1,204 accounts". */
export const counted =
    (one: string, many: string) =>
    (n: number): string =>
        n === 1 ? `1 ${one}` : `${n.toLocaleString()} ${many}`;
