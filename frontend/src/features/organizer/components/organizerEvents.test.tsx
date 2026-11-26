import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { catalogApi } from '~features/catalog/api/catalogApi';
import { organizerEventsApi } from '../api/organizerEventsApi';
import type { OrganizerEvent, OrganizerEventSummary, Page } from '../types';

const technology = { id: 'cat-tech', name: 'Technology', slug: 'technology', description: null };

const summary = (overrides: Partial<OrganizerEventSummary> = {}): OrganizerEventSummary => ({
    id: 'event-1',
    slug: 'kathmandu-tech-meetup-abc234',
    title: 'Kathmandu Tech Meetup',
    status: 'Draft',
    mode: 'Physical',
    categoryName: 'Technology',
    timeZoneId: 'Asia/Kathmandu',
    startsAt: { utc: '2027-03-20T12:15:00Z', local: '2027-03-20T18:00:00+05:45' },
    ...overrides,
});

const page = (
    items: OrganizerEventSummary[],
    overrides: Partial<Page<OrganizerEventSummary>> = {},
) => ({
    items,
    page: 1,
    pageSize: 20,
    totalCount: items.length,
    totalPages: items.length === 0 ? 0 : 1,
    hasNextPage: false,
    ...overrides,
});

const created: OrganizerEvent = {
    id: 'event-new',
    slug: 'design-sprint-xyz789',
    title: 'Design Sprint',
    summary: null,
    description: null,
    category: { id: technology.id, name: technology.name, slug: technology.slug },
    format: 'Workshop',
    mode: 'Physical',
    status: 'Draft',
    timeZoneId: 'Asia/Kathmandu',
    startsAt: { utc: '2027-04-10T04:15:00Z', local: '2027-04-10T10:00:00+05:45' },
    endsAt: { utc: '2027-04-10T10:15:00Z', local: '2027-04-10T16:00:00+05:45' },
    bookingOpensAt: null,
    bookingClosesAt: null,
    capacity: 30,
    bookingModel: 'TicketsOnly',
    slotCapacityPolicy: 'SharedEventCapacity',
    venue: null,
    online: null,
    coverImage: null,
    gallery: [],
    missingForPublish: [
        'Add the venue: name, address, city and country.',
        'Add at least one ticket type that is on sale (status Active).',
    ],
    nextStatuses: ['Published', 'Cancelled'],
    publishedAtUtc: null,
    cancelledAtUtc: null,
    cancellationReason: null,
    createdAtUtc: '2026-11-26T10:00:00Z',
    updatedAtUtc: null,
    version: 'a1b2c3',
};

afterEach(() => tokenStore.clear());

describe('my events', () => {
    it('is only for signed-in users', async () => {
        const { router } = await renderApp('/organizer/events');

        expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
        expect(router.state.location.search).toEqual({ redirect: '/organizer/events' });
    });

    it('lists the organizer’s events with status and local start time', async () => {
        vi.spyOn(organizerEventsApi, 'list').mockResolvedValue(
            page([
                summary(),
                summary({
                    id: 'event-2',
                    title: 'Design Sprint',
                    status: 'Published',
                    mode: 'Online',
                }),
            ]),
        );

        await renderApp('/organizer/events', { signedIn: true });

        const list = await screen.findByRole('list', { name: 'Your events' });
        const items = within(list).getAllByRole('listitem');
        expect(items).toHaveLength(2);
        const [first, second] = items;
        if (!first || !second) throw new Error('expected two events');
        expect(within(first).getByText('Kathmandu Tech Meetup')).toBeInTheDocument();
        expect(within(first).getByText('Draft')).toBeInTheDocument();
        expect(within(first).getByText(/2027/)).toHaveTextContent(/6:00\s?PM|18:00/);
        expect(within(second).getByText('Published')).toBeInTheDocument();
        expect(within(second).getByText('Technology · Online')).toBeInTheDocument();
        expect(within(first).getByRole('link')).toHaveAttribute(
            'href',
            '/organizer/events/event-1',
        );
    });

    it('invites a first-time organizer to create an event', async () => {
        vi.spyOn(organizerEventsApi, 'list').mockResolvedValue(page([]));

        await renderApp('/organizer/events', { signedIn: true });

        expect(await screen.findByText('You have no events yet')).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Create your first event' })).toHaveAttribute(
            'href',
            '/organizer/events/new',
        );
    });

    it('pages through many events via the URL', async () => {
        const list = vi.spyOn(organizerEventsApi, 'list').mockImplementation(async (p) =>
            page([summary({ id: `event-p${p}`, title: `Event on page ${p}` })], {
                page: p,
                totalCount: 45,
                totalPages: 3,
                hasNextPage: p < 3,
            }),
        );
        const { router } = await renderApp('/organizer/events', { signedIn: true });
        await screen.findByText('Event on page 1');

        await userEvent.click(screen.getByRole('button', { name: 'Go to page 2' }));

        expect(await screen.findByText('Event on page 2')).toBeInTheDocument();
        expect(router.state.location.search).toEqual({ page: 2 });
        expect(list).toHaveBeenLastCalledWith(2);
    });

    it('is reachable from the main navigation once signed in', async () => {
        vi.spyOn(organizerEventsApi, 'list').mockResolvedValue(page([]));
        await renderApp('/', { signedIn: true });

        await userEvent.click(
            within(screen.getByRole('navigation', { name: 'Main' })).getByRole('link', {
                name: 'My events',
            }),
        );

        expect(await screen.findByRole('heading', { name: 'My events' })).toBeInTheDocument();
    });
});

describe('create event', () => {
    const fillRequired = async (): Promise<void> => {
        await userEvent.type(await screen.findByLabelText(/^title/i), 'Design Sprint');
        await userEvent.click(screen.getByRole('combobox', { name: /category/i }));
        await userEvent.click(await screen.findByRole('option', { name: 'Technology' }));
        await userEvent.click(screen.getByRole('combobox', { name: /format/i }));
        await userEvent.click(await screen.findByRole('option', { name: 'Workshop' }));
        await userEvent.clear(screen.getByRole('combobox', { name: /time zone/i }));
        await userEvent.type(
            screen.getByRole('combobox', { name: /time zone/i }),
            'Asia/Kathmandu',
        );
        await userEvent.click(await screen.findByRole('option', { name: 'Asia/Kathmandu' }));
        fireEvent.change(screen.getByLabelText(/^starts/i), {
            target: { value: '2027-04-10T10:00' },
        });
        fireEvent.change(screen.getByLabelText(/^ends/i), {
            target: { value: '2027-04-10T16:00' },
        });
    };

    beforeEach(() => {
        vi.spyOn(catalogApi, 'listCategories').mockResolvedValue([technology]);
    });

    it('explains what is missing before sending anything', async () => {
        const create = vi.spyOn(organizerEventsApi, 'create');
        await renderApp('/organizer/events/new', { signedIn: true });

        await userEvent.click(await screen.findByRole('button', { name: 'Save draft' }));

        expect(await screen.findByText('At least 3 characters')).toBeInTheDocument();
        expect(screen.getByText('Choose a category')).toBeInTheDocument();
        expect(screen.getByText('Choose when the event starts')).toBeInTheDocument();
        expect(create).not.toHaveBeenCalled();
    });

    it('asks about slot capacity only when the event uses time slots', async () => {
        await renderApp('/organizer/events/new', { signedIn: true });
        await screen.findByRole('button', { name: 'Save draft' });

        expect(
            screen.queryByRole('radiogroup', { name: 'Time slot places' }),
        ).not.toBeInTheDocument();
        await userEvent.click(screen.getByRole('radio', { name: /^Time slots/ }));
        expect(screen.getByRole('radiogroup', { name: 'Time slot places' })).toBeInTheDocument();
    });

    it('saves a draft with local times and opens it', async () => {
        const create = vi.spyOn(organizerEventsApi, 'create').mockResolvedValue(created);
        vi.spyOn(organizerEventsApi, 'get').mockResolvedValue(created);
        const { router } = await renderApp('/organizer/events/new', { signedIn: true });

        await fillRequired();
        await userEvent.type(screen.getByLabelText(/overall capacity/i), '30');
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));

        expect(await screen.findByRole('heading', { name: 'Design Sprint' })).toBeInTheDocument();
        expect(router.state.location.pathname).toBe('/organizer/events/event-new');
        expect(create).toHaveBeenCalledWith(
            expect.objectContaining({
                title: 'Design Sprint',
                categoryId: 'cat-tech',
                format: 'Workshop',
                timeZoneId: 'Asia/Kathmandu',
                startsAtLocal: '2027-04-10T10:00',
                endsAtLocal: '2027-04-10T16:00',
                capacity: 30,
                bookingModel: 'TicketsOnly',
                slotCapacityPolicy: null,
            }),
        );
        expect(screen.getByText(/Draft saved/)).toBeInTheDocument();
        // The checklist shows what to do next.
        const checklist = screen.getByRole('list', { name: 'Still needed before publishing' });
        expect(within(checklist).getAllByRole('listitem')).toHaveLength(2);
    });

    it('shows the server’s field errors on the matching fields', async () => {
        vi.spyOn(organizerEventsApi, 'create').mockRejectedValue(
            new ApiError({
                status: 400,
                code: 'VALIDATION_FAILED',
                message: 'The event has invalid fields.',
                fieldErrors: { startsAtLocal: ['The event must start in the future.'] },
            }),
        );
        await renderApp('/organizer/events/new', { signedIn: true });

        await fillRequired();
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));

        expect(await screen.findByText('The event must start in the future.')).toBeInTheDocument();
        expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    });

    it('shows other failures with their reference', async () => {
        vi.spyOn(organizerEventsApi, 'create').mockRejectedValue(
            new ApiError({
                status: 500,
                code: 'INTERNAL_ERROR',
                message: 'An unexpected error occurred.',
                traceId: 'trace-42',
            }),
        );
        await renderApp('/organizer/events/new', { signedIn: true });

        await fillRequired();
        await userEvent.click(screen.getByRole('button', { name: 'Save draft' }));

        const alert = await screen.findByRole('alert');
        expect(alert).toHaveTextContent('An unexpected error occurred.');
        expect(alert).toHaveTextContent('trace-42');
        await waitFor(() =>
            expect(screen.getByRole('button', { name: 'Save draft' })).toBeEnabled(),
        );
    });
});
