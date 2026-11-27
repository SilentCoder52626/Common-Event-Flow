import { filterCount, modesOf, parseDiscoverSearch, toSearchQuery } from './discoverSearch';

describe('parseDiscoverSearch', () => {
    it('keeps valid values and drops defaults, junk and unknown keys', () => {
        expect(
            parseDiscoverSearch({
                q: '  design  ',
                category: 'Technology',
                mode: 'online,HYBRID,teleport',
                price: 'free',
                available: true,
                from: '2027-03-20',
                to: '2027-02-31x',
                page: 1,
                other: 'x',
            }),
        ).toEqual({
            q: 'design',
            category: 'technology',
            mode: 'Online,Hybrid',
            price: 'free',
            available: true,
            from: '2027-03-20',
        });
    });

    it('treats numbers in text fields as text and ignores every-mode selections', () => {
        expect(parseDiscoverSearch({ q: 2027, mode: 'Physical,Online,Hybrid', page: '3' })).toEqual(
            { q: '2027', page: 3 },
        );
        expect(parseDiscoverSearch({ price: 'cheap', available: 'yes', page: -2 })).toEqual({});
    });
});

describe('toSearchQuery', () => {
    it('turns the visitor’s days into instants covering the whole "to" day', () => {
        const query = toSearchQuery({ from: '2027-03-20', to: '2027-03-21', page: 2 });

        expect(query.from).toBe(new Date('2027-03-20T00:00:00').toISOString());
        expect(query.to).toBe(new Date('2027-03-22T00:00:00').toISOString());
        expect(query).toMatchObject({ page: 2, pageSize: 12 });
    });
});

describe('helpers', () => {
    it('lists modes in a fixed order and counts filters, not the text or page', () => {
        expect(modesOf('hybrid, physical')).toEqual(['Physical', 'Hybrid']);
        expect(filterCount({ q: 'x', page: 3, city: 'Pokhara', price: 'paid' })).toBe(2);
    });
});
