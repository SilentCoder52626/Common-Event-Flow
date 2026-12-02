import type { DailySales } from '../types';

export interface DayPoint {
    date: string;
    places: number;
    bookings: number;
}

/** The most days the chart shows; older days stay in the table. */
export const maxDays = 60;

const addDays = (iso: string, days: number): string => {
    const d = new Date(`${iso}T00:00:00Z`);
    d.setUTCDate(d.getUTCDate() + days);
    return d.toISOString().slice(0, 10);
};

/**
 * One point per calendar day from the first sale to the last, with the quiet days as zero, so the
 * time axis is honest (gaps are days, not missing bars). Currencies are combined: places and
 * bookings do not depend on them. Only the latest maxDays days are kept.
 */
export function dailySeries(daily: DailySales[]): DayPoint[] {
    if (daily.length === 0) return [];
    const byDay = new Map<string, DayPoint>();
    for (const d of daily) {
        const p = byDay.get(d.date) ?? { date: d.date, places: 0, bookings: 0 };
        byDay.set(d.date, { ...p, places: p.places + d.places, bookings: p.bookings + d.bookings });
    }
    const dates = [...byDay.keys()].sort();
    const first = dates[0] as string;
    const last = dates[dates.length - 1] as string;
    const series: DayPoint[] = [];
    for (let day = first; day <= last; day = addDays(day, 1)) {
        series.push(byDay.get(day) ?? { date: day, places: 0, bookings: 0 });
    }
    return series.slice(-maxDays);
}

/** A clean axis top: 1, 2, 5 × 10ⁿ, at least the largest value (and at least 1). */
export function niceMax(value: number): number {
    if (value <= 1) return 1;
    const power = 10 ** Math.floor(Math.log10(value));
    const step = [1, 2, 5, 10].find((s) => s * power >= value) ?? 10;
    return step * power;
}

/** "2 Mar": a day as people read it. The date is already the event's own day. */
export const shortDay = (iso: string): string =>
    new Intl.DateTimeFormat(undefined, { day: 'numeric', month: 'short', timeZone: 'UTC' }).format(
        new Date(`${iso}T00:00:00Z`),
    );
