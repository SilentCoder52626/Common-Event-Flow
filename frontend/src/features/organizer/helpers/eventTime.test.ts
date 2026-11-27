import { formatEventShort, viewerTimeRange } from './eventTime';

// 20 Mar 2027, 18:00-21:00 in Kathmandu (UTC+5:45).
const start = '2027-03-20T12:15:00Z';
const end = '2027-03-20T15:15:00Z';

describe('formatEventShort', () => {
    it('shows the event-zone time, with the year only when it is not this year', () => {
        const thisYear = formatEventShort(
            start,
            'Asia/Kathmandu',
            new Date('2027-01-05T00:00:00Z'),
        );
        const otherYear = formatEventShort(
            start,
            'Asia/Kathmandu',
            new Date('2026-11-27T00:00:00Z'),
        );

        expect(thisYear).toMatch(/Mar 20/);
        expect(thisYear).toMatch(/6:00/);
        expect(thisYear).not.toMatch(/2027/);
        expect(otherYear).toMatch(/2027/);
    });
});

describe('viewerTimeRange', () => {
    it('is null when the viewer’s clock reads the same as the event’s', () => {
        expect(viewerTimeRange(start, end, 'Asia/Kathmandu', 'Asia/Kathmandu')).toBeNull();
        // A different zone name with the same offset at that moment reads the same too.
        expect(viewerTimeRange(start, end, 'Europe/London', 'UTC')).toBeNull();
    });

    it('shows the range in the viewer’s zone when it differs', () => {
        const range = viewerTimeRange(start, end, 'Asia/Kathmandu', 'America/New_York');

        expect(range).toMatch(/8:15/); // 12:15 UTC is 8:15 AM in New York (EDT)
        expect(range).toMatch(/11:15/);
    });
});
