import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderApp } from '@/test/renderApp';
import { catalogApi } from '~features/catalog/api/catalogApi';
import { eventsApi } from '~features/events/api/eventsApi';
import { card, page } from '~features/events/testing/fixtures';
import type { EventCard, EventListing } from '~features/events/types';

const lists = (byListing: Partial<Record<EventListing, EventCard[]>>) =>
    vi
        .spyOn(eventsApi, 'list')
        .mockImplementation((listing) => Promise.resolve(byListing[listing] ?? []));

beforeEach(() => {
    vi.spyOn(catalogApi, 'listCategories').mockResolvedValue([
        { id: 'cat-tech', name: 'Technology', slug: 'technology', description: null },
        { id: 'cat-biz', name: 'Business', slug: 'business-professional', description: null },
    ]);
});

describe('discovery home', () => {
    it('shows featured and upcoming events and hides an empty popular list', async () => {
        lists({
            featured: [card({ id: 'f', title: 'Startup Night', slug: 'startup-night-1' })],
            upcoming: [card()],
            popular: [],
        });

        await renderApp('/');

        const featured = await screen.findByRole('list', { name: 'Featured events' });
        const link = within(featured).getByRole('link', { name: /startup night/i });
        expect(link).toHaveAttribute('href', '/events/startup-night-1');
        const upcoming = await screen.findByRole('list', { name: 'Coming up events' });
        expect(within(upcoming).getByText('Kathmandu Design Sprint')).toBeInTheDocument();
        expect(within(upcoming).getByText('From NPR 500.00')).toBeInTheDocument();
        expect(within(upcoming).getByText('Booking open')).toBeInTheDocument();
        expect(within(upcoming).getByText('Kathmandu, Nepal · Technology')).toBeInTheDocument();
        await waitFor(() =>
            expect(screen.queryByRole('heading', { name: 'Popular' })).not.toBeInTheDocument(),
        );
    });

    it('says so when nothing is coming up', async () => {
        lists({});

        await renderApp('/');

        expect(await screen.findByText(/no upcoming events yet/i)).toBeInTheDocument();
        expect(screen.queryByRole('heading', { name: 'Featured' })).not.toBeInTheDocument();
    });

    it('searches and browses categories into the search page', async () => {
        lists({});
        const search = vi.spyOn(eventsApi, 'search').mockResolvedValue(page([card()]));
        const { router } = await renderApp('/');

        expect(await screen.findByRole('link', { name: 'Business' })).toHaveAttribute(
            'href',
            '/events?category=business-professional',
        );

        await userEvent.type(
            screen.getByRole('textbox', { name: 'Search events' }),
            'design sprint',
        );
        await userEvent.click(screen.getByRole('button', { name: 'Search' }));

        await screen.findByRole('heading', { name: 'Explore events', level: 1 });
        expect(router.state.location.search).toEqual({ q: 'design sprint' });
        expect(search).toHaveBeenCalledWith(
            expect.objectContaining({ q: 'design sprint', page: 1 }),
        );
    });
});
