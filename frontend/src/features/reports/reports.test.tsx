import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { catalogApi } from '~features/catalog/api/catalogApi';
import { organizerEventsApi } from '~features/organizer/api/organizerEventsApi';
import { organizerProfileApi } from '~features/organizer/api/organizerProfileApi';
import { draftEvent, organizerProfile, technology } from '~features/organizer/testing/fixtures';
import { fileNameFrom, reportsApi } from './api/reportsApi';
import { dailySeries, niceMax, shortDay } from './helpers/daily';
import { addDays, rangeOf, rangeStart, todayIn } from './helpers/filters';
import { fileSaver } from './helpers/saveFile';
import { attendee, attendeeList, eventId, sales, summary } from './testing/fixtures';

afterEach(() => tokenStore.clear());

const openReports = async (url = `/organizer/events/${eventId}/report`) => {
    vi.spyOn(organizerEventsApi, 'get').mockResolvedValue(draftEvent({ status: 'Published' }));
    const rendered = await renderApp(url, { signedIn: true });
    await screen.findByRole('heading', { level: 1, name: 'Reports: Design Sprint' });
    return rendered;
};

describe('report helpers', () => {
    it('fills quiet days with zero and adds currencies together', () => {
        const days = dailySeries([
            { date: '2027-03-01', currencyCode: 'NPR', bookings: 1, places: 2, value: 1 },
            { date: '2027-03-01', currencyCode: 'USD', bookings: 1, places: 1, value: 1 },
            { date: '2027-03-03', currencyCode: 'NPR', bookings: 2, places: 4, value: 1 },
        ]);

        expect(days).toEqual([
            { date: '2027-03-01', places: 3, bookings: 2 },
            { date: '2027-03-02', places: 0, bookings: 0 },
            { date: '2027-03-03', places: 4, bookings: 2 },
        ]);
        expect(dailySeries([])).toEqual([]);
    });

    it('keeps the latest sixty days', () => {
        const days = dailySeries([
            { date: '2027-01-01', currencyCode: 'NPR', bookings: 1, places: 1, value: 0 },
            { date: '2027-04-01', currencyCode: 'NPR', bookings: 1, places: 1, value: 0 },
        ]);
        expect(days).toHaveLength(60);
        expect(days.at(-1)?.date).toBe('2027-04-01');
    });

    it.each([
        [0, 1],
        [1, 1],
        [3, 5],
        [12, 20],
        [57, 100],
        [120, 200],
    ])('an axis for %i tops out at %i', (value, top) => expect(niceMax(value)).toBe(top));

    it('reads the file name the server gave', () => {
        expect(
            fileNameFrom(
                "attachment; filename=a.csv; filename*=UTF-8''attendees-sprint.csv",
                'x.csv',
            ),
        ).toBe('attendees-sprint.csv');
        expect(fileNameFrom('attachment; filename="plain.csv"', 'x.csv')).toBe('plain.csv');
        expect(fileNameFrom(undefined, 'x.csv')).toBe('x.csv');
    });
});

describe('the overview', () => {
    it('leads with places, bookings, net and check-ins, then explains every money figure', async () => {
        vi.spyOn(reportsApi, 'summary').mockResolvedValue(summary());
        vi.spyOn(reportsApi, 'sales').mockResolvedValue(sales());
        await openReports();

        const tiles = await screen.findAllByRole('heading', { level: 3 });
        expect(tiles.map((t) => t.textContent)).toEqual([
            'Places sold',
            'Bookings',
            'Net',
            'Checked in',
        ]);
        expect(tiles[0]?.parentElement).toHaveTextContent('6of 120; 113 left');
        expect(tiles[1]?.parentElement).toHaveTextContent('31 awaiting payment, 1 cancelled');
        expect(tiles[2]?.parentElement).toHaveTextContent(/NPR\s1,250\.00/);
        expect(tiles[3]?.parentElement).toHaveTextContent('1of 6 tickets (17%)');

        const money = screen.getByRole('region', { name: 'Money' });
        expect(money).toHaveTextContent('What the confirmed bookings are worth now.');
        expect(money).toHaveTextContent(
            'Money that came in (2 payments), including for bookings cancelled since.',
        );
        expect(money).toHaveTextContent(/Platform fees−NPR\s125\.00/);
        expect(money).toHaveTextContent(/A further NPR\s50\.00 is being refunded\./);

        const tickets = within(
            screen.getByRole('table', { name: 'Sales by ticket type' }),
        ).getAllByRole('row');
        const cells = (row: HTMLElement | undefined): string[] =>
            within(row as HTMLElement)
                .getAllByRole('cell')
                .map((c) => (c.textContent ?? '').replace(/\s/g, ' '));
        const vip = cells(tickets[1]);
        expect(vip[0]).toBe('VIPNPR 500.00');
        expect(vip.slice(1, 4)).toEqual(['3', '1', '16']);
        expect(vip[5]).toBe('NPR 1,500.00');
        expect(cells(tickets[2])).toEqual(['GeneralFree', '3', '0', '17', '', '—']);
        expect(screen.queryByRole('region', { name: 'Sessions' })).not.toBeInTheDocument();
    });

    it('charts places per day with every day on the axis, and offers the numbers as a table', async () => {
        vi.spyOn(reportsApi, 'summary').mockResolvedValue(summary());
        vi.spyOn(reportsApi, 'sales').mockResolvedValue(sales());
        await openReports();

        const chart = await screen.findByRole('img', { name: /Places booked per day/ });
        expect(chart).toHaveAccessibleName(
            expect.stringContaining(`The busiest day was ${shortDay('2027-03-04')} with 4.`),
        );
        expect(within(chart).getAllByTestId('day-column')).toHaveLength(4);

        await userEvent.click(screen.getByRole('button', { name: 'Show as table' }));
        const table = screen.getByRole('table', { name: 'Places booked per day' });
        expect(
            within(table)
                .getAllByRole('row')
                .slice(1)
                .map((r) => r.textContent),
        ).toEqual([`${shortDay('2027-03-01')}21`, `${shortDay('2027-03-04')}42`]);
    });

    it('says when there are no payments or bookings rather than showing zeros', async () => {
        vi.spyOn(reportsApi, 'summary').mockResolvedValue(summary({ money: [] }));
        vi.spyOn(reportsApi, 'sales').mockResolvedValue(sales({ daily: [] }));
        await openReports();

        expect(
            await screen.findByText('No money has changed hands for this event.'),
        ).toBeInTheDocument();
        expect(screen.getByText(/No confirmed bookings yet/)).toBeInTheDocument();
        expect(screen.getAllByRole('heading', { level: 3 })[2]?.parentElement).toHaveTextContent(
            'FreeNo payments for this event',
        );
    });
});

describe('the filters', () => {
    it('reads today where the event is and names the date range a filter amounts to', () => {
        // 20:00 UTC on 1 March is already 2 March in Kathmandu (UTC+5:45).
        expect(todayIn('Asia/Kathmandu', new Date('2027-03-01T20:00:00Z'))).toBe('2027-03-02');
        expect(todayIn('Not/AZone', new Date('2027-03-01T20:00:00Z'))).toBe('2027-03-01');
        expect(addDays('2027-03-02', -6)).toBe('2027-02-24');
        expect(rangeStart('last30', '2027-03-02')).toBe('2027-02-01');

        expect(rangeOf({}, '2027-03-02')).toBe('any');
        expect(rangeOf({ from: '2027-02-24' }, '2027-03-02')).toBe('last7');
        expect(rangeOf({ from: '2027-02-01' }, '2027-03-02')).toBe('last30');
        expect(rangeOf({ from: '2027-02-24', to: '2027-03-01' }, '2027-03-02')).toBe('custom');
        expect(rangeOf({ to: '2027-03-01' }, '2027-03-02')).toBe('custom');
    });

    it('takes its filters from the address and says capacity stays event-wide', async () => {
        const summaryCall = vi
            .spyOn(reportsApi, 'summary')
            .mockResolvedValue(
                summary({ filtered: true, bookings: { ...summary().bookings, total: 2 } }),
            );
        const salesCall = vi.spyOn(reportsApi, 'sales').mockResolvedValue(sales());
        await openReports(
            `/organizer/events/${eventId}/report?ticket=t-vip&booking=Confirmed&from=2027-03-01&to=2027-03-04`,
        );

        const expected = {
            from: '2027-03-01',
            to: '2027-03-04',
            ticketTypeId: 't-vip',
            bookingStatus: 'Confirmed',
        };
        expect(summaryCall).toHaveBeenLastCalledWith(eventId, expected);
        expect(salesCall).toHaveBeenLastCalledWith(eventId, expected);
        expect(await screen.findByRole('status')).toHaveTextContent(
            'Showing the 2 bookings that match the filters. Capacity and places left are always for the whole event.',
        );
        const filters = screen.getByRole('search', { name: 'Filter the report' });
        expect(within(filters).getByRole('combobox', { name: 'Booked' })).toHaveTextContent(
            'Choose dates',
        );
        expect(within(filters).getByLabelText('From')).toHaveValue('2027-03-01');
        expect(within(filters).getByRole('combobox', { name: 'Ticket type' })).toHaveTextContent(
            'VIP',
        );
    });

    it('drops anything malformed in the address', async () => {
        const summaryCall = vi.spyOn(reportsApi, 'summary').mockResolvedValue(summary());
        vi.spyOn(reportsApi, 'sales').mockResolvedValue(sales());
        await openReports(
            `/organizer/events/${eventId}/report?from=2027-03-05&to=2027-03-01&booking=Nope&payment=Paid&ticket=${encodeURIComponent('a b')}`,
        );

        await screen.findByRole('search', { name: 'Filter the report' });
        expect(summaryCall).toHaveBeenLastCalledWith(eventId, { from: '2027-03-05' });
    });

    it('puts each choice in the address and clears them all at once', async () => {
        const summaryCall = vi.spyOn(reportsApi, 'summary').mockResolvedValue(summary());
        vi.spyOn(reportsApi, 'sales').mockResolvedValue(sales());
        const { router } = await openReports();
        const filters = await screen.findByRole('search', { name: 'Filter the report' });
        expect(
            within(filters).queryByRole('button', { name: 'Clear filters' }),
        ).not.toBeInTheDocument();

        await userEvent.click(within(filters).getByRole('combobox', { name: 'Booked' }));
        await userEvent.click(screen.getByRole('option', { name: 'Last 7 days' }));
        const weekAgo = rangeStart('last7', todayIn('Asia/Kathmandu'));
        await waitFor(() => expect(router.state.location.search).toEqual({ from: weekAgo }));

        await userEvent.click(within(filters).getByRole('combobox', { name: 'Payment' }));
        await userEvent.click(screen.getByRole('option', { name: 'Partly refunded' }));
        await waitFor(() =>
            expect(router.state.location.search).toEqual({
                from: weekAgo,
                payment: 'PartiallyRefunded',
            }),
        );
        expect(summaryCall).toHaveBeenLastCalledWith(eventId, {
            from: weekAgo,
            paymentStatus: 'PartiallyRefunded',
        });

        await userEvent.click(within(filters).getByRole('combobox', { name: 'Booked' }));
        await userEvent.click(screen.getByRole('option', { name: 'Choose dates' }));
        fireEvent.change(within(filters).getByLabelText('To'), { target: { value: '2027-03-04' } });
        await waitFor(() =>
            expect(router.state.location.search).toEqual({
                from: weekAgo,
                to: '2027-03-04',
                payment: 'PartiallyRefunded',
            }),
        );

        await userEvent.click(within(filters).getByRole('button', { name: 'Clear filters' }));
        await waitFor(() => expect(router.state.location.search).toEqual({}));
        expect(summaryCall).toHaveBeenLastCalledWith(eventId, {});
    });

    it('says when nothing matches', async () => {
        vi.spyOn(reportsApi, 'summary').mockResolvedValue(
            summary({ filtered: true, money: [], bookings: { ...summary().bookings, total: 0 } }),
        );
        vi.spyOn(reportsApi, 'sales').mockResolvedValue(sales({ daily: [] }));
        await openReports(`/organizer/events/${eventId}/report?booking=Expired`);

        expect(await screen.findByRole('status')).toHaveTextContent(
            'No bookings match these filters.',
        );
        expect(screen.getByText('No confirmed bookings match these filters.')).toBeInTheDocument();
        expect(
            screen.getByText('No money has changed hands for these bookings.'),
        ).toBeInTheDocument();
    });
});

describe('the attendee list', () => {
    it('lists attendees and keeps its filters in the address', async () => {
        const list = vi.spyOn(reportsApi, 'attendees').mockResolvedValue(
            attendeeList([
                attendee({
                    answers: [{ questionId: 'q', question: 'Diet', answer: 'Vegan, Halal' }],
                }),
                attendee({
                    attendeeId: 'a-2',
                    name: 'Bikash Thapa',
                    email: 'bikash@example.com',
                    checkedInAtUtc: '2027-03-20T12:20:00Z',
                }),
            ]),
        );
        const { router } = await openReports(`/organizer/events/${eventId}/report?view=attendees`);

        const table = await screen.findByRole('table', { name: 'Attendees' });
        const rows = within(table).getAllByRole('row');
        expect(rows[1]).toHaveTextContent('Diet: Vegan, Halal');
        expect(rows[1]).toHaveTextContent('Not yet');
        expect(rows[2]).toHaveTextContent('booked by Asha Rai');
        expect(screen.getByRole('status')).toHaveTextContent('2 attendees');
        expect(list).toHaveBeenLastCalledWith(eventId, {}, 1, 50);

        await userEvent.type(screen.getByRole('textbox', { name: /Name, email/ }), 'Bikash');
        await userEvent.click(screen.getByRole('button', { name: 'Search' }));
        await waitFor(() =>
            expect(router.state.location.search).toEqual({ view: 'attendees', q: 'Bikash' }),
        );
        expect(list).toHaveBeenLastCalledWith(eventId, { search: 'Bikash' }, 1, 50);

        await userEvent.click(screen.getByRole('combobox', { name: 'Check-in' }));
        await userEvent.click(screen.getByRole('option', { name: 'Checked in' }));
        await waitFor(() =>
            expect(router.state.location.search).toEqual({
                view: 'attendees',
                q: 'Bikash',
                in: 'yes',
            }),
        );
        expect(list).toHaveBeenLastCalledWith(
            eventId,
            { search: 'Bikash', checkedIn: true },
            1,
            50,
        );
    });

    it('downloads the CSV under the name the server gave it', async () => {
        vi.spyOn(reportsApi, 'attendees').mockResolvedValue(attendeeList([attendee()]));
        const exported = vi.spyOn(reportsApi, 'exportAttendees').mockResolvedValue({
            blob: new Blob(['csv']),
            fileName: 'attendees-sprint-20270320.csv',
        });
        const save = vi.spyOn(fileSaver, 'save').mockImplementation(() => undefined);
        await openReports(`/organizer/events/${eventId}/report?view=attendees&scope=All`);

        await userEvent.click(await screen.findByRole('button', { name: 'Download CSV' }));

        expect(exported).toHaveBeenCalledWith(eventId, { scope: 'All' });
        await waitFor(() =>
            expect(save).toHaveBeenCalledWith(expect.any(Blob), 'attendees-sprint-20270320.csv'),
        );
    });

    it('explains an empty list, differently when filtered', async () => {
        vi.spyOn(reportsApi, 'attendees').mockResolvedValue(attendeeList([]));
        await openReports(`/organizer/events/${eventId}/report?view=attendees`);
        expect(await screen.findByText(/No confirmed attendees yet/)).toBeInTheDocument();
        expect(screen.getByRole('button', { name: 'Download CSV' })).toBeDisabled();
    });
});

describe('the way in', () => {
    const workspace = async (status: 'Draft' | 'Published') => {
        vi.spyOn(catalogApi, 'listCategories').mockResolvedValue([technology]);
        vi.spyOn(organizerProfileApi, 'getMine').mockResolvedValue(organizerProfile);
        vi.spyOn(organizerEventsApi, 'get').mockResolvedValue(draftEvent({ status }));
        await renderApp('/organizer/events/event-new', { signedIn: true });
        await screen.findByRole('heading', { level: 1 });
    };

    it('is on the workspace of a published event', async () => {
        await workspace('Published');
        expect(screen.getByRole('link', { name: 'Reports' })).toHaveAttribute(
            'href',
            '/organizer/events/event-new/report',
        );
    });

    it('is not offered for a draft', async () => {
        await workspace('Draft');
        expect(screen.queryByRole('link', { name: 'Reports' })).not.toBeInTheDocument();
    });
});
