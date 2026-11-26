import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { catalogApi } from '~features/catalog/api/catalogApi';
import { organizerEventsApi } from '../api/organizerEventsApi';
import { organizerProfileApi } from '../api/organizerProfileApi';
import { draftEvent, organizerProfile, technology } from '../testing/fixtures';
import type { OrganizerEvent } from '../types';

const URL = '/organizer/events/event-new';

const open = async (event: OrganizerEvent, url = URL, { hasProfile = true } = {}) => {
    vi.spyOn(catalogApi, 'listCategories').mockResolvedValue([technology]);
    vi.spyOn(organizerProfileApi, 'getMine').mockResolvedValue(
        hasProfile ? organizerProfile : null,
    );
    const get = vi.spyOn(organizerEventsApi, 'get').mockResolvedValue(event);
    const rendered = await renderApp(url, { signedIn: true });
    await screen.findByRole('heading', { name: event.title, level: 1 });
    return { ...rendered, get };
};

const checklist = (): HTMLElement =>
    screen.getByRole('list', { name: 'Still needed before publishing' });

afterEach(() => tokenStore.clear());

describe('event workspace: publishing readiness', () => {
    it('lists what blocks publishing, including a missing organizer profile', async () => {
        await open(draftEvent(), URL, { hasProfile: false });

        const items = await waitFor(() => {
            const found = within(checklist()).getAllByRole('listitem');
            expect(found).toHaveLength(3);
            return found;
        });
        expect(items[0]).toHaveTextContent('Create your organizer profile');
        expect(items[1]).toHaveTextContent('Add the venue.');
    });

    it('creates the organizer profile from the checklist', async () => {
        const create = vi.spyOn(organizerProfileApi, 'create').mockResolvedValue(organizerProfile);
        await open(draftEvent(), URL, { hasProfile: false });

        await userEvent.click(await screen.findByRole('button', { name: 'Create profile' }));
        const dialog = screen.getByRole('dialog', { name: 'Your organizer profile' });
        expect(within(dialog).getByLabelText(/organizer name/i)).toHaveValue('Asha Rai');
        await userEvent.clear(within(dialog).getByLabelText(/organizer name/i));
        await userEvent.type(within(dialog).getByLabelText(/organizer name/i), 'KTM Design Guild');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Create profile' }));

        await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
        expect(create).toHaveBeenCalledWith(
            expect.objectContaining({ displayName: 'KTM Design Guild', publicEmail: null }),
        );
        expect(within(checklist()).queryByText(/organizer profile/)).not.toBeInTheDocument();
    });

    it('says when everything is in place', async () => {
        await open(draftEvent({ missingForPublish: [] }));
        expect(await screen.findByText('Ready to publish.')).toBeInTheDocument();
    });
});

describe('event workspace: status actions', () => {
    it('publishes and shows the event as live', async () => {
        const publish = vi.spyOn(organizerEventsApi, 'publish').mockResolvedValue(
            draftEvent({
                status: 'Published',
                missingForPublish: [],
                publishedAtUtc: '2026-11-26T11:00:00Z',
                nextStatuses: ['Unpublished', 'Cancelled', 'Completed'],
                version: 'v2',
            }),
        );
        await open(draftEvent({ missingForPublish: [] }));

        await userEvent.click(screen.getByRole('button', { name: 'Publish' }));

        expect(await screen.findByText(/Live: the event is public/)).toBeInTheDocument();
        expect(screen.getByText('Published. Your event is now public.')).toBeInTheDocument();
        expect(publish).toHaveBeenCalledWith('event-new');
        expect(screen.getByRole('button', { name: 'Unpublish' })).toBeInTheDocument();
    });

    it('lists every reason the server refuses to publish', async () => {
        vi.spyOn(organizerEventsApi, 'publish').mockRejectedValue(
            new ApiError({
                status: 422,
                code: 'EVENT_NOT_PUBLISHABLE',
                message: 'The event cannot be published yet.',
                fieldErrors: {
                    publish: [
                        "Ticket allocations add up to 40 places, more than the event's capacity of 30.",
                        'The event has already started. Change the date first.',
                    ],
                },
            }),
        );
        await open(draftEvent({ missingForPublish: [] }));

        await userEvent.click(screen.getByRole('button', { name: 'Publish' }));

        const alert = await screen.findByRole('alert');
        expect(alert).toHaveTextContent('The event cannot be published yet');
        expect(within(alert).getAllByRole('listitem')).toHaveLength(2);
    });

    it('cancels only with a reason attendees can read, then locks the event', async () => {
        const live = draftEvent({
            status: 'Published',
            publishedAtUtc: '2026-11-26T11:00:00Z',
            nextStatuses: ['Unpublished', 'Cancelled', 'Completed'],
            missingForPublish: [],
        });
        const cancel = vi.spyOn(organizerEventsApi, 'cancel').mockResolvedValue({
            ...live,
            status: 'Cancelled',
            nextStatuses: [],
            cancellationReason: 'The venue flooded and is closed.',
            cancelledAtUtc: '2026-11-27T09:00:00Z',
            version: 'v3',
        });
        await open(live);

        await userEvent.click(screen.getByRole('button', { name: 'Cancel event' }));
        const dialog = screen.getByRole('dialog', { name: 'Cancel this event?' });
        const confirm = within(dialog).getByRole('button', { name: 'Cancel event' });
        await userEvent.type(within(dialog).getByLabelText(/reason for attendees/i), 'Flooded');
        expect(confirm).toBeDisabled();
        await userEvent.type(
            within(dialog).getByLabelText(/reason for attendees/i),
            ' venue, sorry.',
        );
        await userEvent.click(confirm);

        expect(
            await screen.findByText(/Cancelled: The venue flooded and is closed\./),
        ).toBeInTheDocument();
        expect(cancel).toHaveBeenCalledWith('event-new', 'Flooded venue, sorry.');
        expect(screen.queryByRole('button', { name: 'Save changes' })).not.toBeInTheDocument();
        expect(screen.getByLabelText(/^title/i)).toBeDisabled();
    });

    it('asks before unpublishing', async () => {
        const unpublish = vi.spyOn(organizerEventsApi, 'unpublish').mockResolvedValue(
            draftEvent({
                status: 'Unpublished',
                publishedAtUtc: '2026-11-26T11:00:00Z',
                missingForPublish: [],
            }),
        );
        await open(
            draftEvent({
                status: 'Published',
                publishedAtUtc: '2026-11-26T11:00:00Z',
                nextStatuses: ['Unpublished', 'Cancelled', 'Completed'],
            }),
        );

        await userEvent.click(screen.getByRole('button', { name: 'Unpublish' }));
        await userEvent.click(
            within(screen.getByRole('dialog')).getByRole('button', { name: 'Unpublish' }),
        );

        expect(await screen.findByText(/Hidden from the public/)).toBeInTheDocument();
        expect(unpublish).toHaveBeenCalledOnce();
    });

    it('offers "completed" only once the event has ended', async () => {
        await open(
            draftEvent({
                status: 'Published',
                publishedAtUtc: '2026-11-26T11:00:00Z',
                nextStatuses: ['Unpublished', 'Cancelled', 'Completed'],
            }),
        );
        expect(screen.getByRole('button', { name: 'Mark as completed' })).toBeDisabled();
    });
});

describe('event workspace: editing details', () => {
    it('saves changes with the version it loaded and keeps the new version', async () => {
        const update = vi
            .spyOn(organizerEventsApi, 'update')
            .mockResolvedValueOnce(draftEvent({ title: 'Design Sprint 2027', version: 'v2' }))
            .mockResolvedValueOnce(draftEvent({ title: 'Design Sprint Kathmandu', version: 'v3' }));
        await open(draftEvent());

        const save = screen.getByRole('button', { name: 'Save changes' });
        expect(save).toBeDisabled();
        await userEvent.clear(screen.getByLabelText(/^title/i));
        await userEvent.type(screen.getByLabelText(/^title/i), 'Design Sprint 2027');
        await userEvent.click(save);
        expect(
            await screen.findByRole('heading', { name: 'Design Sprint 2027', level: 1 }),
        ).toBeInTheDocument();

        await userEvent.clear(screen.getByLabelText(/^title/i));
        await userEvent.type(screen.getByLabelText(/^title/i), 'Design Sprint Kathmandu');
        await userEvent.click(screen.getByRole('button', { name: 'Save changes' }));
        await screen.findByRole('heading', { name: 'Design Sprint Kathmandu', level: 1 });

        expect(update.mock.calls[0]?.[1]).toMatchObject({
            title: 'Design Sprint 2027',
            version: 'v1',
            startsAtLocal: '2027-04-10T10:00',
        });
        expect(update.mock.calls[0]?.[1]).not.toHaveProperty('mode');
        expect(update.mock.calls[1]?.[1]).toMatchObject({ version: 'v2' });
    });

    it('explains a conflicting change and loads the latest version', async () => {
        vi.spyOn(organizerEventsApi, 'update').mockRejectedValue(
            new ApiError({
                status: 409,
                code: 'STALE_VERSION',
                message: 'This event was changed since you opened it.',
            }),
        );
        const { get } = await open(draftEvent());
        get.mockResolvedValue(draftEvent({ title: 'Renamed in another tab', version: 'v2' }));

        await userEvent.type(screen.getByLabelText(/^title/i), ' edited');
        await userEvent.click(screen.getByRole('button', { name: 'Save changes' }));
        expect(await screen.findByText(/changed elsewhere/)).toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: 'Load latest' }));

        expect(
            await screen.findByRole('heading', { name: 'Renamed in another tab', level: 1 }),
        ).toBeInTheDocument();
        await waitFor(() =>
            expect(screen.getByLabelText(/^title/i)).toHaveValue('Renamed in another tab'),
        );
        expect(screen.queryByText(/changed elsewhere/)).not.toBeInTheDocument();
    });

    it('locks how attendees book once the event has been published', async () => {
        await open(
            draftEvent({
                status: 'Published',
                publishedAtUtc: '2026-11-26T11:00:00Z',
                nextStatuses: ['Unpublished', 'Cancelled', 'Completed'],
            }),
        );

        const bookingModel = screen.getByRole('radiogroup', { name: 'Attendees book' });
        for (const option of within(bookingModel).getAllByRole('radio')) {
            expect(option).toBeDisabled();
        }
        expect(screen.getByRole('combobox', { name: /time zone/i })).toBeDisabled();
        expect(screen.getByText('Cannot change after publishing.')).toBeInTheDocument();
        expect(screen.getByLabelText(/^title/i)).toBeEnabled();
    });
});

describe('event workspace: location', () => {
    it('opens on the tab named in the URL and saves a hybrid location', async () => {
        const setLocation = vi.spyOn(organizerEventsApi, 'setLocation').mockResolvedValue(
            draftEvent({
                mode: 'Hybrid',
                missingForPublish: [
                    'Add at least one ticket type that is on sale (status Active).',
                ],
                version: 'v2',
            }),
        );
        await open(draftEvent(), `${URL}?tab=location`);

        expect(screen.getByRole('tab', { name: 'Location' })).toHaveAttribute(
            'aria-selected',
            'true',
        );
        await userEvent.click(screen.getByRole('radio', { name: 'In person and online' }));
        await userEvent.type(screen.getByLabelText(/venue name/i), 'Hotel Annapurna');
        await userEvent.type(screen.getByLabelText(/^address/i), 'Durbar Marg');
        await userEvent.type(screen.getByLabelText(/^city/i), 'Kathmandu');
        await userEvent.click(screen.getByRole('combobox', { name: /platform/i }));
        await userEvent.click(await screen.findByRole('option', { name: 'Zoom' }));
        await userEvent.type(screen.getByLabelText(/join link/i), 'https://zoom.us/j/123');
        expect(screen.getByText(/never appear on the public event page/)).toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: 'Save location' }));

        expect(await screen.findByText('Location saved.')).toBeInTheDocument();
        expect(setLocation).toHaveBeenCalledWith('event-new', {
            mode: 'Hybrid',
            venue: expect.objectContaining({
                venueName: 'Hotel Annapurna',
                countryCode: 'NP',
                latitude: null,
            }),
            online: { platform: 'Zoom', joinUrl: 'https://zoom.us/j/123', joinInstructions: null },
        });
        expect(within(checklist()).getAllByRole('listitem')).toHaveLength(1);
    });

    it('shows the server’s venue errors on the right fields', async () => {
        vi.spyOn(organizerEventsApi, 'setLocation').mockRejectedValue(
            new ApiError({
                status: 400,
                code: 'VALIDATION_FAILED',
                message: 'Invalid location.',
                fieldErrors: { 'venue.countryCode': ['Use a two-letter country code, e.g. NP.'] },
            }),
        );
        await open(draftEvent(), `${URL}?tab=location`);

        await userEvent.type(screen.getByLabelText(/venue name/i), 'Hall');
        await userEvent.type(screen.getByLabelText(/^address/i), 'Street 1');
        await userEvent.type(screen.getByLabelText(/^city/i), 'Pokhara');
        await userEvent.clear(screen.getByLabelText(/country code/i));
        await userEvent.type(screen.getByLabelText(/country code/i), 'XX');
        await userEvent.click(screen.getByRole('button', { name: 'Save location' }));

        expect(
            await screen.findByText('Use a two-letter country code, e.g. NP.'),
        ).toBeInTheDocument();
    });
});
