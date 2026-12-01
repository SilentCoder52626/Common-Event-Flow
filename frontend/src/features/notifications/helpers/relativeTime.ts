const units: [Intl.RelativeTimeFormatUnit, number][] = [
    ['year', 365 * 24 * 3600],
    ['month', 30 * 24 * 3600],
    ['week', 7 * 24 * 3600],
    ['day', 24 * 3600],
    ['hour', 3600],
    ['minute', 60],
];

/** "just now", "5 minutes ago", "yesterday", "3 weeks ago": how recent a notification is. */
export function relativeTime(utc: string, nowMs: number): string {
    const seconds = Math.round((Date.parse(utc) - nowMs) / 1000);
    if (Math.abs(seconds) < 45) return 'just now';
    const format = new Intl.RelativeTimeFormat(undefined, { numeric: 'auto' });
    for (const [unit, size] of units) {
        if (Math.abs(seconds) >= size) return format.format(Math.round(seconds / size), unit);
    }
    return format.format(Math.round(seconds / 60), 'minute');
}
