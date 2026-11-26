import {
    emptyEventForm,
    eventFormSchema,
    toCreateRequest,
    type EventFormValues,
} from './eventForm';
import {
    browserTimeZone,
    currentZoneName,
    formatEventDateTime,
    timeZoneOptions,
} from './eventTime';

const valid = (overrides: Partial<EventFormValues> = {}): EventFormValues => ({
    ...emptyEventForm('Asia/Kathmandu'),
    title: 'Kathmandu Tech Meetup',
    categoryId: '0b6c1f0a-1d1e-4c51-9a01-000000000001',
    format: 'Community',
    startsAtLocal: '2027-03-20T18:00',
    endsAtLocal: '2027-03-20T21:00',
    ...overrides,
});

const errorsOf = (values: EventFormValues): Record<string, string> => {
    const result = eventFormSchema.safeParse(values);
    return result.success
        ? {}
        : Object.fromEntries(result.error.issues.map((i) => [i.path.join('.'), i.message]));
};

describe('event form rules', () => {
    it('accepts a complete event', () => {
        expect(errorsOf(valid())).toEqual({});
    });

    it('reports every missing required field', () => {
        expect(Object.keys(errorsOf(emptyEventForm('Asia/Kathmandu'))).sort()).toEqual(
            ['categoryId', 'endsAtLocal', 'format', 'startsAtLocal', 'title'].sort(),
        );
    });

    it('needs the end after the start, and at most 60 days later', () => {
        expect(errorsOf(valid({ endsAtLocal: '2027-03-20T18:00' }))).toEqual({
            endsAtLocal: 'Must be after the start',
        });
        expect(errorsOf(valid({ endsAtLocal: '2027-05-20T18:00' }))).toHaveProperty('endsAtLocal');
    });

    it('checks the optional booking window', () => {
        expect(
            errorsOf(
                valid({
                    bookingOpensAtLocal: '2027-03-01T09:00',
                    bookingClosesAtLocal: '2027-02-01T09:00',
                }),
            ),
        ).toEqual({ bookingClosesAtLocal: 'Must be after booking opens' });
        expect(errorsOf(valid({ bookingClosesAtLocal: '2027-03-20T22:00' }))).toEqual({
            bookingClosesAtLocal: 'Booking cannot stay open after the event ends',
        });
        expect(errorsOf(valid({ bookingClosesAtLocal: '2027-03-20T21:00' }))).toEqual({});
    });

    it.each(['0', '-3', '2.5', 'ten', '100001'])('rejects capacity %s', (capacity) => {
        expect(errorsOf(valid({ capacity }))).toHaveProperty('capacity');
    });

    it('bounds the title length', () => {
        expect(errorsOf(valid({ title: 'ab' }))).toHaveProperty('title');
        expect(errorsOf(valid({ title: 'x'.repeat(151) }))).toHaveProperty('title');
    });
});

describe('create request', () => {
    it('sends wall-clock times as entered and empty optionals as null', () => {
        expect(toCreateRequest(valid({ summary: '  ', capacity: '' }))).toEqual({
            title: 'Kathmandu Tech Meetup',
            summary: null,
            description: null,
            categoryId: '0b6c1f0a-1d1e-4c51-9a01-000000000001',
            format: 'Community',
            mode: 'Physical',
            timeZoneId: 'Asia/Kathmandu',
            startsAtLocal: '2027-03-20T18:00',
            endsAtLocal: '2027-03-20T21:00',
            bookingOpensAtLocal: null,
            bookingClosesAtLocal: null,
            capacity: null,
            bookingModel: 'TicketsOnly',
            slotCapacityPolicy: null,
        });
    });

    it('sends the slot rule only for events with slots', () => {
        const request = toCreateRequest(
            valid({
                bookingModel: 'SlotsOnly',
                slotCapacityPolicy: 'IndependentSessions',
                capacity: '40',
            }),
        );
        expect(request).toMatchObject({ slotCapacityPolicy: 'IndependentSessions', capacity: 40 });
    });
});

describe('event times', () => {
    it('shows the time in the event’s zone, not the viewer’s', () => {
        // 12:15 UTC is 18:00 in Kathmandu (UTC+5:45).
        const text = formatEventDateTime('2027-03-20T12:15:00Z', 'Asia/Kathmandu');
        expect(text).toMatch(/6:00\s?PM|18:00/);
        expect(text).toMatch(/2027/);
    });

    it('still shows something for an unknown zone', () => {
        expect(formatEventDateTime('2027-03-20T12:15:00Z', 'Nowhere/City')).toMatch(/2027/);
    });
});

describe('time zones', () => {
    it('offers current IANA names, not the legacy ones some browsers report', () => {
        const zones = timeZoneOptions();
        expect(zones).toContain('Asia/Kathmandu');
        expect(zones).toContain('Asia/Kolkata');
        expect(zones).not.toContain('Asia/Katmandu');
        expect(zones).not.toContain('Asia/Calcutta');
        expect(new Set(zones).size).toBe(zones.length);
    });

    it('defaults to the browser’s zone under its current name', () => {
        vi.spyOn(Intl.DateTimeFormat.prototype, 'resolvedOptions').mockReturnValue({
            timeZone: 'Asia/Katmandu',
        } as Intl.ResolvedDateTimeFormatOptions);
        expect(browserTimeZone()).toBe('Asia/Kathmandu');
        expect(currentZoneName('Europe/London')).toBe('Europe/London');
    });
});
