import { draftEvent, slot } from '../testing/fixtures';
import { formatEventTimeRange } from './eventTime';
import {
    emptySlotForm,
    slotFormSchema,
    slotFromType,
    slotRulesFor,
    toSlotRequest,
    type SlotFormValues,
} from './slotForm';

const slotsOnly = draftEvent({ bookingModel: 'SlotsOnly' });
const combined = draftEvent({ bookingModel: 'TicketsAndSlots' });
const decimals = (code: string): number => (code === 'JPY' ? 0 : 2);
const valid = (overrides: Partial<SlotFormValues> = {}): SlotFormValues => ({
    ...slotFromType(slot()),
    ...overrides,
});
const errorsOf = (v: SlotFormValues, event = slotsOnly, held = 0): Record<string, string> => {
    const result = slotFormSchema(slotRulesFor(event, decimals, held)).safeParse(v);
    return result.success
        ? {}
        : Object.fromEntries(result.error.issues.map((i) => [i.path.join('.'), i.message]));
};

describe('slot form rules', () => {
    it('accepts a slot inside the event (event 10:00-16:00)', () => {
        expect(errorsOf(valid())).toEqual({});
        expect(
            errorsOf(valid({ startsAtLocal: '2027-04-10T10:00', endsAtLocal: '2027-04-10T16:00' })),
        ).toEqual({});
    });

    it('keeps the slot within the event and after its own start', () => {
        expect(errorsOf(valid({ startsAtLocal: '2027-04-10T09:00' }))).toEqual({
            startsAtLocal: 'The slot must fall within the event’s start and end',
        });
        expect(errorsOf(valid({ endsAtLocal: '2027-04-10T16:30' }))).toHaveProperty(
            'startsAtLocal',
        );
        expect(errorsOf(valid({ endsAtLocal: '2027-04-10T10:00' }))).toEqual({
            endsAtLocal: 'Must be after the start',
        });
    });

    it('needs a price for slot-only events but not when tickets set the price', () => {
        expect(errorsOf(valid({ price: '' }))).toHaveProperty('price');
        expect(errorsOf(valid({ price: '9.999' }))).toEqual({ price: 'At most 2 decimal places' });
        expect(errorsOf(valid({ price: '', currencyCode: '' }), combined)).toEqual({});
    });

    it('protects places already booked and checks per-order limits', () => {
        expect(errorsOf(valid({ capacity: '14' }), slotsOnly, 15)).toEqual({
            capacity: 'At least 15: that many places are already booked or held',
        });
        expect(errorsOf(valid({ capacity: '5', maxPerOrder: '6' }))).toEqual({
            maxPerOrder: 'Cannot exceed the slot’s capacity',
        });
    });

    it('stops sales by the end of the slot', () => {
        expect(errorsOf(valid({ salesEndAtLocal: '2027-04-10T12:30' }))).toEqual({
            salesEndAtLocal: 'Sales cannot continue after the slot ends',
        });
        expect(errorsOf(valid({ salesEndAtLocal: '2027-04-10T11:00' }))).toEqual({});
    });
});

describe('slot request', () => {
    it('sends a price only for slot-only events', () => {
        expect(toSlotRequest(valid(), true)).toMatchObject({
            price: 300,
            currencyCode: 'NPR',
            room: 'Hall B',
        });
        expect(toSlotRequest(valid(), false)).toMatchObject({ price: null, currencyCode: null });
    });

    it('starts a new slot at the event start, an hour long', () => {
        expect(emptySlotForm(slotsOnly, 'NPR')).toMatchObject({
            startsAtLocal: '2027-04-10T10:00',
            endsAtLocal: '2027-04-10T11:00',
            currencyCode: 'NPR',
            status: 'Open',
        });
        expect(emptySlotForm(combined, null).currencyCode).toBe('');
    });

    it('shows a same-day slot as one range in the event’s zone', () => {
        const text = formatEventTimeRange(
            '2027-04-10T04:15:00Z',
            '2027-04-10T06:15:00Z',
            'Asia/Kathmandu',
        );
        expect(text).toMatch(/10:00\s?AM – 12:00\s?PM GMT\+5:45/);
        expect(text.match(/2027/g)).toHaveLength(1);
        expect(
            formatEventTimeRange(
                '2027-04-10T04:15:00Z',
                '2027-04-11T06:15:00Z',
                'Asia/Kathmandu',
            ).match(/2027/g),
        ).toHaveLength(2);
    });
});
