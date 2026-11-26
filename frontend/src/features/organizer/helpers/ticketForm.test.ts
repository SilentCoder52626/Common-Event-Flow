import {
    emptyTicketForm,
    ticketFormSchema,
    ticketFromType,
    toTicketRequest,
    type TicketFormValues,
} from './ticketForm';
import { formatMoney } from './money';
import { ticket } from '../testing/fixtures';

const decimals = (code: string): number => ({ NPR: 2, JPY: 0, KWD: 3 })[code] ?? 2;
const valid = (overrides: Partial<TicketFormValues> = {}): TicketFormValues => ({
    ...emptyTicketForm('NPR'),
    name: 'Early Bird',
    price: '500',
    allocatedQuantity: '50',
    ...overrides,
});
const errorsOf = (v: TicketFormValues, held = 0): Record<string, string> => {
    const result = ticketFormSchema(decimals, held).safeParse(v);
    return result.success
        ? {}
        : Object.fromEntries(result.error.issues.map((i) => [i.path.join('.'), i.message]));
};

describe('ticket form rules', () => {
    it('accepts a normal ticket and a free one', () => {
        expect(errorsOf(valid())).toEqual({});
        expect(errorsOf(valid({ price: '0' }))).toEqual({});
    });

    it('follows the currency’s decimal places', () => {
        expect(errorsOf(valid({ price: '499.99' }))).toEqual({});
        expect(errorsOf(valid({ price: '499.995' }))).toEqual({
            price: 'At most 2 decimal places',
        });
        expect(errorsOf(valid({ price: '1000.5', currencyCode: 'JPY' }))).toEqual({
            price: 'JPY has no decimal places',
        });
        expect(errorsOf(valid({ price: '1.125', currencyCode: 'KWD' }))).toEqual({});
    });

    it.each(['', '-1', 'abc', '10000001'])('rejects price %s', (price) => {
        expect(errorsOf(valid({ price }))).toHaveProperty('price');
    });

    it('keeps complimentary tickets free', () => {
        expect(errorsOf(valid({ isComplimentary: true }))).toHaveProperty('price');
        expect(errorsOf(valid({ isComplimentary: true, price: '0' }))).toEqual({});
    });

    it('checks per-order limits against each other and the quantity', () => {
        expect(errorsOf(valid({ minPerOrder: '4', maxPerOrder: '2' }))).toEqual({
            maxPerOrder: 'Cannot be less than the minimum',
        });
        expect(errorsOf(valid({ allocatedQuantity: '5', maxPerOrder: '6' }))).toEqual({
            maxPerOrder: 'Cannot exceed the quantity available',
        });
        expect(errorsOf(valid({ minPerOrder: '101' }))).toHaveProperty('minPerOrder');
    });

    it('never lets the quantity drop below places already booked or held', () => {
        expect(errorsOf(valid({ allocatedQuantity: '29' }), 30)).toEqual({
            allocatedQuantity: 'At least 30: that many places are already booked or held',
        });
        expect(errorsOf(valid({ allocatedQuantity: '30', maxPerOrder: '10' }), 30)).toEqual({});
    });

    it('needs sales to end after they start', () => {
        expect(
            errorsOf(
                valid({
                    salesStartAtLocal: '2027-03-01T09:00',
                    salesEndAtLocal: '2027-02-01T09:00',
                }),
            ),
        ).toEqual({
            salesEndAtLocal: 'Must be after sales start',
        });
    });
});

describe('ticket request', () => {
    it('round-trips a saved ticket and sends empty optionals as null', () => {
        const values = ticketFromType(ticket());
        expect(values).toMatchObject({
            price: '500',
            allocatedQuantity: '50',
            salesEndAtLocal: '2027-03-01T23:59',
        });
        expect(
            toTicketRequest({ ...values, minPerOrder: '', maxPerOrder: '', description: '  ' }),
        ).toEqual({
            name: 'Early Bird',
            description: null,
            price: 500,
            currencyCode: 'NPR',
            allocatedQuantity: 50,
            minPerOrder: null,
            maxPerOrder: null,
            salesStartAtLocal: null,
            salesEndAtLocal: '2027-03-01T23:59',
            status: 'Active',
            isComplimentary: false,
        });
    });

    it('formats prices in their currency', () => {
        expect(formatMoney(1500, 'NPR')).toMatch(/1,500\.00/);
        expect(formatMoney(1500, 'JPY')).not.toMatch(/\.00/);
    });
});
