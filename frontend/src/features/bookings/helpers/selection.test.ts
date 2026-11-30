import { decodeLines, encodeLines, quantityBounds, stepQuantity } from './selection';

const t = '0b6c1f0a-1d1e-4c51-9a01-000000000001';
const s = '0b6c1f0a-1d1e-4c51-9a01-000000000002';

describe('lines in the URL', () => {
    it('round-trips tickets, slots and combinations', () => {
        const lines = [
            { ticketTypeId: t, eventSlotId: null, quantity: 2 },
            { ticketTypeId: null, eventSlotId: s, quantity: 1 },
            { ticketTypeId: t, eventSlotId: s, quantity: 3 },
        ];
        expect(encodeLines(lines)).toBe(`${t}..2,.${s}.1,${t}.${s}.3`);
        expect(decodeLines(encodeLines(lines))).toEqual(lines);
    });

    it('drops anything malformed, repeated or out of range', () => {
        expect(
            decodeLines(`${t}..0,${t}..101,not-a-guid..1,..2,${t}..1.5,${t}..2,${t}..3`),
        ).toEqual([{ ticketTypeId: t, eventSlotId: null, quantity: 2 }]);
        expect(decodeLines(42)).toEqual([]);
        expect(decodeLines(undefined)).toEqual([]);
    });
});

describe('quantity stepper', () => {
    it('jumps between 0 and the minimum and stays within the maximum', () => {
        const bounds = quantityBounds({ minPerOrder: 2, maxPerOrder: 4, placesLeft: null });
        expect(stepQuantity(0, 1, bounds)).toBe(2);
        expect(stepQuantity(2, 1, bounds)).toBe(3);
        expect(stepQuantity(4, 1, bounds)).toBe(4);
        expect(stepQuantity(3, -1, bounds)).toBe(2);
        expect(stepQuantity(2, -1, bounds)).toBe(0);
        expect(stepQuantity(0, -1, bounds)).toBe(0);
    });

    it('never offers more than the places left, and nothing when the minimum does not fit', () => {
        expect(quantityBounds({ minPerOrder: 1, maxPerOrder: 10, placesLeft: 3 })).toEqual({
            min: 1,
            max: 3,
        });
        const tooFew = quantityBounds({ minPerOrder: 2, maxPerOrder: 10, placesLeft: 1 });
        expect(stepQuantity(0, 1, tooFew)).toBe(0);
    });
});
