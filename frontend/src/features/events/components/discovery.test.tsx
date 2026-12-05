import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { renderApp } from '@/test/renderApp';
import { catalogApi } from '~features/catalog/api/catalogApi';
import { eventsApi, publicOrganizersApi } from '../api/eventsApi';
import { availability, card, page, publicEvent, publicOrganizer } from '../testing/fixtures';

const notFound = () =>
    new ApiError({ status: 404, code: 'NOT_FOUND', message: 'Event not found.' });

beforeEach(() => {
    vi.spyOn(catalogApi, 'listCategories').mockResolvedValue([
        { id: 'cat-tech', name: 'Technology', slug: 'technology', description: null },
    ]);
});

describe('search', () => {
    it('reads the filters from the URL and lists the results', async () => {
        const search = vi.spyOn(eventsApi, 'search').mockResolvedValue(page([card()]));

        await renderApp(
            '/events?q=design&category=technology&mode=Online,Hybrid&price=free&from=2027-03-20',
        );

        expect(await screen.findByRole('status')).toHaveTextContent('1 event');
        expect(search).toHaveBeenCalledWith({
            q: 'design',
            category: 'technology',
            city: undefined,
            mode: 'Online,Hybrid',
            price: 'free',
            available: undefined,
            from: new Date('2027-03-20T00:00:00').toISOString(),
            to: undefined,
            page: 1,
            pageSize: 12,
        });
        expect(screen.getByRole('textbox', { name: 'Search events' })).toHaveValue('design');
        expect(screen.getByRole('radio', { name: 'Free' })).toBeChecked();
        expect(screen.getByRole('checkbox', { name: 'In person' })).not.toBeChecked();
        expect(screen.getByRole('button', { name: 'Clear (4)' })).toBeInTheDocument();
    });

    it('applies filters to the URL and starts again from page one', async () => {
        const search = vi.spyOn(eventsApi, 'search').mockResolvedValue(page([card()]));
        const { router } = await renderApp('/events?q=design&page=3');
        await screen.findByRole('list', { name: 'Search results' });

        await userEvent.click(screen.getByRole('radio', { name: 'Paid' }));
        await waitFor(() =>
            expect(router.state.location.search).toEqual({ q: 'design', price: 'paid' }),
        );

        await userEvent.click(screen.getByRole('checkbox', { name: 'Online' }));
        await waitFor(() =>
            expect(router.state.location.search).toEqual({
                q: 'design',
                price: 'paid',
                mode: 'Physical,Hybrid',
            }),
        );
        await userEvent.click(screen.getByRole('switch', { name: 'Bookable now' }));
        await waitFor(() =>
            expect(router.state.location.search).toMatchObject({ available: true }),
        );
        expect(search).toHaveBeenLastCalledWith(
            expect.objectContaining({
                price: 'paid',
                mode: 'Physical,Hybrid',
                available: true,
                page: 1,
            }),
        );

        await userEvent.click(screen.getByRole('button', { name: 'Clear (3)' }));
        await waitFor(() => expect(router.state.location.search).toEqual({ q: 'design' }));
    });

    it('offers to clear an empty search and pages through results', async () => {
        const search = vi
            .spyOn(eventsApi, 'search')
            .mockResolvedValueOnce(page([]))
            .mockResolvedValue(page([card()], { totalCount: 30, totalPages: 3 }));
        const { router } = await renderApp('/events?city=Nowhere');

        expect(await screen.findByText('No events match your search.')).toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: 'Clear search and filters' }));
        await waitFor(() => expect(router.state.location.search).toEqual({}));

        await userEvent.click(await screen.findByRole('button', { name: 'Go to page 2' }));
        await waitFor(() => expect(router.state.location.search).toEqual({ page: 2 }));
        expect(search).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2 }));
    });
});

describe('event page', () => {
    it('shows when, where, who and what can be booked, without join details', async () => {
        vi.spyOn(eventsApi, 'getBySlug').mockResolvedValue(publicEvent());
        vi.spyOn(eventsApi, 'getAvailability').mockResolvedValue(availability());

        await renderApp('/events/kathmandu-design-sprint-ab12cd');

        expect(
            await screen.findByRole('heading', { level: 1, name: 'Kathmandu Design Sprint' }),
        ).toBeInTheDocument();
        expect(screen.getByText('Event time zone: Asia/Kathmandu')).toBeInTheDocument();
        expect(screen.getByText(/6:00\s?PM/)).toBeInTheDocument();
        expect(screen.getByText('Hotel Annapurna')).toBeInTheDocument();
        expect(
            screen.getByText('Join details are sent to attendees after booking.'),
        ).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'KTM Tech Circle' })).toHaveAttribute(
            'href',
            '/organizers/org-1',
        );
        expect(screen.getByText(/without a refund/)).toBeInTheDocument();

        const booking = screen.getByRole('complementary', { name: 'Booking' });
        expect(await within(booking).findByText('Booking is open')).toBeInTheDocument();
        expect(within(booking).getByText('87 left for this event')).toBeInTheDocument();
        const tickets = within(booking).getByRole('list', { name: 'Tickets' });
        expect(within(tickets).getByText('40 left')).toBeInTheDocument();
        expect(within(tickets).getByText('Sold out')).toBeInTheDocument();
        expect(within(booking).getByRole('button', { name: 'One more General' })).toBeEnabled();
        expect(within(booking).getByRole('button', { name: 'One more VIP' })).toBeDisabled();
        expect(within(booking).getByRole('button', { name: 'Continue' })).toBeDisabled();
        expect(document.body.textContent).not.toMatch(/zoom\.us|passcode/i);
    });

    it('adds the visitor’s own time when their clock differs from the event’s', async () => {
        const real = Intl.DateTimeFormat.prototype.resolvedOptions;
        vi.spyOn(Intl.DateTimeFormat.prototype, 'resolvedOptions').mockImplementation(function (
            this: Intl.DateTimeFormat,
        ) {
            return { ...real.call(this), timeZone: 'America/New_York' };
        });
        vi.spyOn(eventsApi, 'getBySlug').mockResolvedValue(publicEvent());
        vi.spyOn(eventsApi, 'getAvailability').mockResolvedValue(availability());

        await renderApp('/events/kathmandu-design-sprint-ab12cd');

        expect(await screen.findByText(/^Your time: .*8:15/)).toBeInTheDocument();
    });

    it('explains a cancelled event and does not offer booking', async () => {
        vi.spyOn(eventsApi, 'getBySlug').mockResolvedValue(
            publicEvent({ status: 'Cancelled', cancellationReason: 'The venue flooded.' }),
        );
        const live = vi.spyOn(eventsApi, 'getAvailability');

        await renderApp('/events/kathmandu-design-sprint-ab12cd');

        expect(await screen.findByText('This event has been cancelled.')).toBeInTheDocument();
        expect(screen.getByText(/the venue flooded/i)).toBeInTheDocument();
        expect(
            screen.getByText('This event was cancelled, so it cannot be booked.'),
        ).toBeInTheDocument();
        expect(live).not.toHaveBeenCalled();
    });

    it('shows booking that has not opened yet', async () => {
        vi.spyOn(eventsApi, 'getBySlug').mockResolvedValue(publicEvent());
        vi.spyOn(eventsApi, 'getAvailability').mockResolvedValue(
            availability({
                bookingState: 'NotYetOpen',
                isBookable: false,
                bookingOpensAt: { utc: '2027-03-01T03:15:00Z', local: '2027-03-01T09:00:00+05:45' },
            }),
        );

        await renderApp('/events/kathmandu-design-sprint-ab12cd');

        expect(await screen.findByText(/^Booking opens .*Mar 1, 2027/)).toBeInTheDocument();
    });

    it('says when an event does not exist', async () => {
        vi.spyOn(eventsApi, 'getBySlug').mockRejectedValue(notFound());

        await renderApp('/events/no-such-event');

        expect(await screen.findByRole('heading', { name: 'Event not found' })).toBeInTheDocument();
        expect(
            within(screen.getByRole('main')).getByRole('link', { name: 'Explore events' }),
        ).toHaveAttribute('href', '/events');
    });
});

describe('organizer page', () => {
    it('shows the profile with upcoming events, and past ones on their tab', async () => {
        vi.spyOn(publicOrganizersApi, 'get').mockResolvedValue(publicOrganizer);
        const listEvents = vi
            .spyOn(publicOrganizersApi, 'listEvents')
            .mockImplementation((_, period) =>
                Promise.resolve(
                    page([card({ title: period === 'past' ? 'Last Year Meetup' : 'Next Meetup' })]),
                ),
            );
        const { router } = await renderApp('/organizers/org-1');

        expect(
            await screen.findByRole('heading', { level: 1, name: 'KTM Tech Circle' }),
        ).toBeInTheDocument();
        expect(screen.getByText('Monthly meetups for builders in Kathmandu.')).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Website' })).toHaveAttribute(
            'rel',
            'noopener noreferrer',
        );
        expect(screen.getByRole('link', { name: 'hello@ktmtech.example' })).toHaveAttribute(
            'href',
            'mailto:hello@ktmtech.example',
        );
        expect(await screen.findByText('Next Meetup')).toBeInTheDocument();

        await userEvent.click(screen.getByRole('tab', { name: 'Past' }));

        expect(await screen.findByText('Last Year Meetup')).toBeInTheDocument();
        expect(router.state.location.search).toEqual({ period: 'past' });
        expect(listEvents).toHaveBeenLastCalledWith('org-1', 'past', 1);
    });

    it('says when an organizer is not available', async () => {
        vi.spyOn(publicOrganizersApi, 'get').mockRejectedValue(notFound());

        await renderApp('/organizers/org-gone');

        expect(
            await screen.findByRole('heading', { name: 'Organizer not found' }),
        ).toBeInTheDocument();
    });
});
