const dateTimeOptions: Intl.DateTimeFormatOptions = {
    weekday: 'short',
    year: 'numeric',
    month: 'short',
    day: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
};

/**
 * A moment as wall-clock time in the event's own zone, with the zone's short name, e.g.
 * "Sat, Mar 20, 2027, 6:00 PM GMT+5:45". Organizers think in the event's local time, wherever
 * they are. (Explicit fields: some engines reject `dateStyle` together with `timeZoneName`.)
 */
export function formatEventDateTime(utc: string, timeZoneId: string): string {
    const date = new Date(utc);
    try {
        return new Intl.DateTimeFormat(undefined, {
            ...dateTimeOptions,
            timeZone: timeZoneId,
            timeZoneName: 'short',
        }).format(date);
    } catch {
        return new Intl.DateTimeFormat(undefined, dateTimeOptions).format(date); // unknown zone
    }
}

/**
 * V8 (Chrome, Edge, Node) still reports some zones by names IANA has since replaced, e.g.
 * "Asia/Katmandu". Both resolve to the same rules everywhere (including the server), but organizers
 * expect the current spelling, and storing one spelling keeps data consistent.
 */
const renamedZones: Record<string, string> = {
    'Asia/Katmandu': 'Asia/Kathmandu',
    'Asia/Calcutta': 'Asia/Kolkata',
    'Asia/Saigon': 'Asia/Ho_Chi_Minh',
    'Asia/Rangoon': 'Asia/Yangon',
    'Europe/Kiev': 'Europe/Kyiv',
    'America/Godthab': 'America/Nuuk',
    'Atlantic/Faeroe': 'Atlantic/Faroe',
    'America/Buenos_Aires': 'America/Argentina/Buenos_Aires',
    'America/Indianapolis': 'America/Indiana/Indianapolis',
    'America/Louisville': 'America/Kentucky/Louisville',
    'Pacific/Ponape': 'Pacific/Pohnpei',
    'Pacific/Truk': 'Pacific/Chuuk',
    'Pacific/Enderbury': 'Pacific/Kanton',
};

export const currentZoneName = (zone: string): string => renamedZones[zone] ?? zone;

/** The browser's own zone (current IANA name), used as the default for new events. */
export function browserTimeZone(): string {
    return currentZoneName(Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC');
}

/** Every IANA zone the browser knows, by current name, sorted, for the time-zone picker. */
export function timeZoneOptions(): string[] {
    const supported = (Intl as { supportedValuesOf?: (key: string) => string[] }).supportedValuesOf;
    const zones = new Set((supported ? supported('timeZone') : []).map(currentZoneName));
    zones.add(browserTimeZone());
    return [...zones].sort((a, b) => a.localeCompare(b));
}

/** Whole days between two `datetime-local` values (fractional), or null if either is unreadable. */
export function daysBetween(fromLocal: string, toLocal: string): number | null {
    const from = Date.parse(fromLocal);
    const to = Date.parse(toLocal);
    return Number.isNaN(from) || Number.isNaN(to) ? null : (to - from) / 86_400_000;
}

/** Formats with the event's zone, falling back to the viewer's zone if it is unknown. */
function inZone(utc: string, timeZoneId: string, options: Intl.DateTimeFormatOptions): string {
    try {
        return new Intl.DateTimeFormat(undefined, { ...options, timeZone: timeZoneId }).format(
            new Date(utc),
        );
    } catch {
        const { timeZoneName: _ignored, ...rest } = options;
        return new Intl.DateTimeFormat(undefined, rest).format(new Date(utc));
    }
}

/**
 * A start–end range in the event's zone. Same day: "Sat, Mar 20, 2027, 6:00 PM – 7:00 PM GMT+5:45";
 * otherwise both ends in full.
 */
export function formatEventTimeRange(startUtc: string, endUtc: string, timeZoneId: string): string {
    const day = (utc: string): string =>
        inZone(utc, timeZoneId, { year: 'numeric', month: '2-digit', day: '2-digit' });
    if (day(startUtc) !== day(endUtc)) {
        return `${formatEventDateTime(startUtc, timeZoneId)} – ${formatEventDateTime(endUtc, timeZoneId)}`;
    }
    const start = inZone(startUtc, timeZoneId, dateTimeOptions);
    const end = inZone(endUtc, timeZoneId, {
        hour: 'numeric',
        minute: '2-digit',
        timeZoneName: 'short',
    });
    return `${start} – ${end}`;
}

/**
 * Compact date for event cards in the event's zone, e.g. "Sat, Mar 20, 6:00 PM GMT+5:45"; the
 * year appears only when it is not the current one.
 */
export function formatEventShort(utc: string, timeZoneId: string, now = new Date()): string {
    const year = (iso: string) => inZone(iso, timeZoneId, { year: 'numeric' });
    return inZone(utc, timeZoneId, {
        weekday: 'short',
        month: 'short',
        day: 'numeric',
        ...(year(utc) === year(now.toISOString()) ? {} : { year: 'numeric' }),
        hour: 'numeric',
        minute: '2-digit',
        timeZoneName: 'short',
    });
}

/**
 * The event's start–end range in the viewer's own zone, or null when the viewer's clock reads the
 * same as the event's (same UTC offset at that moment), so the page does not repeat itself.
 */
export function viewerTimeRange(
    startUtc: string,
    endUtc: string,
    timeZoneId: string,
    viewerZone = browserTimeZone(),
): string | null {
    const offset = (zone: string) => inZone(startUtc, zone, { timeZoneName: 'longOffset' });
    try {
        if (offset(viewerZone) === offset(timeZoneId)) return null;
    } catch {
        return null;
    }
    return formatEventTimeRange(startUtc, endUtc, viewerZone);
}

/** "20", "Mar" and "Mar 2027" in the event's own zone: the date block that leads each row. */
export const eventDateParts = (
    utc: string,
    zone: string,
): { day: string; month: string; rest: string } => {
    const at = new Date(utc);
    const part = (options: Intl.DateTimeFormatOptions): string => {
        try {
            return new Intl.DateTimeFormat(undefined, { ...options, timeZone: zone }).format(at);
        } catch {
            return new Intl.DateTimeFormat(undefined, options).format(at);
        }
    };
    return {
        day: part({ day: 'numeric' }),
        month: part({ month: 'short' }),
        rest: part({ month: 'short', year: 'numeric' }),
    };
};
