import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { catalogApi } from '~features/catalog/api/catalogApi';
import { eventsApi } from '~features/events/api/eventsApi';
import type { EventAvailability } from '~features/events/types';
import { eventMediaApi, eventPolicyApi } from '../api/eventMediaApi';
import { organizerEventsApi } from '../api/organizerEventsApi';
import { organizerProfileApi } from '../api/organizerProfileApi';
import { slotsApi } from '../api/slotsApi';
import { ticketsApi } from '../api/ticketsApi';
import { draftEvent, organizerProfile, slot, technology, ticket } from '../testing/fixtures';
import type { EventPolicy, Media, OrganizerEvent } from '../types';

const currentPolicy = (): EventPolicy => {
    const policy = draftEvent().policy;
    if (!policy) throw new Error('fixture has a policy');
    return policy;
};

const image = (id: string): Media => ({
    id,
    url: `/api/v1/media/events/${id}.webp`,
    width: 1600,
    height: 900,
    contentType: 'image/webp',
});
const png = (bytes = 2048): File => {
    const f = new File(['png'], 'cover.png', { type: 'image/png' });
    Object.defineProperty(f, 'size', { value: bytes });
    return f;
};

const open = async (event: OrganizerEvent, tab: string) => {
    vi.spyOn(catalogApi, 'listCategories').mockResolvedValue([technology]);
    vi.spyOn(organizerProfileApi, 'getMine').mockResolvedValue(organizerProfile);
    const get = vi.spyOn(organizerEventsApi, 'get').mockResolvedValue(event);
    await renderApp(`/organizer/events/event-new?tab=${tab}`, { signedIn: true });
    await screen.findByRole('heading', { name: event.title, level: 1 });
    return { get };
};

afterEach(() => tokenStore.clear());

describe('images', () => {
    it('uploads a cover and shows it', async () => {
        const setCover = vi.spyOn(eventMediaApi, 'setCover').mockResolvedValue(image('cover-1'));
        const { get } = await open(draftEvent(), 'media');
        get.mockResolvedValue(draftEvent({ coverImage: image('cover-1') }));

        await userEvent.upload(screen.getByLabelText('Upload cover'), png());

        expect(
            await screen.findByRole('img', { name: 'Cover image of Design Sprint' }),
        ).toHaveAttribute('src', '/api/v1/media/events/cover-1.webp');
        expect(setCover).toHaveBeenCalledWith('event-new', expect.any(File));
        expect(screen.getByText('Cover image saved.')).toBeInTheDocument();
        expect(screen.getByRole('button', { name: 'Replace cover' })).toBeInTheDocument();
    });

    it('stops wrong files before uploading and shows the server’s reasons', async () => {
        const user = userEvent.setup({ applyAccept: false });
        const add = vi.spyOn(eventMediaApi, 'addToGallery').mockRejectedValue(
            new ApiError({
                status: 400,
                code: 'INVALID_IMAGE',
                message: 'The image must be at least 320×180 pixels.',
            }),
        );
        await open(draftEvent(), 'media');

        await user.upload(
            screen.getByLabelText('Add to gallery'),
            new File(['gif'], 'a.gif', { type: 'image/gif' }),
        );
        expect(await screen.findByText('Choose a JPEG, PNG or WebP image.')).toBeInTheDocument();
        await user.upload(screen.getByLabelText('Add to gallery'), png(6 * 1024 * 1024));
        expect(
            await screen.findByText('This image is 6.0 MB; the limit is 5 MB.'),
        ).toBeInTheDocument();
        expect(add).not.toHaveBeenCalled();

        await user.upload(screen.getByLabelText('Add to gallery'), png());
        expect(
            await screen.findByText('The image must be at least 320×180 pixels.'),
        ).toBeInTheDocument();
    });

    it('removes gallery images and stops adding at ten', async () => {
        const remove = vi.spyOn(eventMediaApi, 'removeFromGallery').mockResolvedValue();
        const gallery = Array.from({ length: 10 }, (_, i) => image(`g${i}`));
        await open(draftEvent({ gallery }), 'media');

        expect(screen.getByText('Gallery (10 of 10)')).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Add to gallery' })).not.toBeInTheDocument();
        expect(screen.getByText(/The gallery is full/)).toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: 'Remove gallery image 3' }));
        await waitFor(() => expect(remove).toHaveBeenCalledWith('event-new', 'g2'));
    });
});

describe('policy', () => {
    it('previews the attendee wording as it changes and saves a new version', async () => {
        const update = vi.spyOn(eventPolicyApi, 'update').mockResolvedValue({
            ...currentPolicy(),
            version: 2,
            refundPercent: 100,
            cancellationDeadlineHours: 48,
            summary: 'Free cancellation until 2 days before the event starts (full refund).',
        });
        await open(draftEvent(), 'policy');

        const preview = screen
            .getByText(/Attendees will see:/)
            .closest('[role="status"]') as HTMLElement;
        expect(preview).toHaveTextContent(
            'Cancellation allowed until 24 hours before the event starts, without a refund.',
        );
        await userEvent.clear(screen.getByLabelText(/deadline/i));
        await userEvent.type(screen.getByLabelText(/deadline/i), '48');
        await userEvent.clear(screen.getByLabelText(/refund/i));
        await userEvent.type(screen.getByLabelText(/refund/i), '100');
        expect(preview).toHaveTextContent(
            'Free cancellation until 2 days before the event starts (full refund).',
        );

        await userEvent.click(screen.getByRole('button', { name: 'Save policy' }));
        await waitFor(() =>
            expect(update).toHaveBeenCalledWith(
                'event-new',
                expect.objectContaining({
                    version: 1,
                    cancellationDeadlineHours: 48,
                    refundPercent: 100,
                }),
            ),
        );
        expect(await screen.findByText(/Policy saved/)).toBeInTheDocument();
    });

    it('hides the deadline when attendees may not cancel', async () => {
        await open(draftEvent(), 'policy');
        await userEvent.click(
            screen.getByRole('switch', { name: 'Attendees may cancel their booking' }),
        );
        expect(screen.queryByLabelText(/deadline/i)).not.toBeInTheDocument();
        expect(screen.getByText(/Bookings cannot be cancelled by attendees\./)).toBeInTheDocument();
    });

    it('handles a policy changed elsewhere', async () => {
        vi.spyOn(eventPolicyApi, 'update').mockRejectedValue(
            new ApiError({ status: 409, code: 'STALE_VERSION', message: 'Changed.' }),
        );
        await open(draftEvent(), 'policy');
        await userEvent.clear(screen.getByLabelText(/refund/i));
        await userEvent.type(screen.getByLabelText(/refund/i), '50');
        await userEvent.click(screen.getByRole('button', { name: 'Save policy' }));
        expect(await screen.findByText(/This policy was changed elsewhere/)).toBeInTheDocument();
    });
});

describe('preview', () => {
    const online = (overrides: Partial<OrganizerEvent> = {}): OrganizerEvent =>
        draftEvent({
            mode: 'Hybrid',
            description: 'Two days of hands-on design.\nBring a laptop.',
            venue: {
                venueName: 'Hotel Annapurna',
                addressLine: 'Durbar Marg',
                city: 'Kathmandu',
                region: null,
                countryCode: 'NP',
                latitude: null,
                longitude: null,
                instructions: null,
            },
            online: {
                platform: 'Zoom',
                joinUrl: 'https://zoom.us/j/secret-123',
                joinInstructions: 'Passcode 4321',
            },
            ...overrides,
        });

    it('shows the public view of a draft without the private join details', async () => {
        vi.spyOn(ticketsApi, 'list').mockResolvedValue([
            ticket(),
            ticket({ id: 'crew', name: 'Crew', status: 'Hidden' }),
        ]);
        const availability = vi.spyOn(eventsApi, 'getAvailability');
        await open(online(), 'preview');

        const article = await screen.findByRole('article', { name: 'Event preview' });
        expect(within(article).getByRole('heading', { name: 'Design Sprint' })).toBeInTheDocument();
        expect(within(article).getByText('Organized by KTM Design Guild')).toBeInTheDocument();
        expect(within(article).getByText('Durbar Marg, Kathmandu, Nepal')).toBeInTheDocument();
        expect(
            within(article).getByText('Join details are sent to attendees after booking.'),
        ).toBeInTheDocument();
        expect(await within(article).findByText('Early Bird')).toBeInTheDocument();
        expect(within(article).queryByText('Crew')).not.toBeInTheDocument();
        expect(within(article).getByText(/without a refund/)).toBeInTheDocument();
        expect(article).not.toHaveTextContent('secret-123');
        expect(article).not.toHaveTextContent('Passcode');
        expect(screen.getByText(/only you can see this event/)).toBeInTheDocument();
        expect(availability).not.toHaveBeenCalled();
    });

    it('shows live places once the event is public', async () => {
        vi.spyOn(slotsApi, 'list').mockResolvedValue([
            slot(),
            slot({
                id: 'slot-2',
                name: 'Workshop B',
                status: 'Cancelled',
                cancellationReason: 'Unwell.',
            }),
        ]);
        vi.spyOn(eventsApi, 'getAvailability').mockResolvedValue({
            slots: [{ id: 'slot-1', saleState: 'OnSale', placesLeft: 3 }],
            tickets: [],
        } as unknown as EventAvailability);
        await open(
            draftEvent({
                bookingModel: 'SlotsOnly',
                status: 'Published',
                publishedAtUtc: '2026-11-26T11:00:00Z',
                nextStatuses: ['Unpublished', 'Cancelled', 'Completed'],
            }),
            'preview',
        );

        const slots = await screen.findByRole('list', { name: 'Time slots in preview' });
        expect(await within(slots).findByText('3 left')).toBeInTheDocument();
        expect(within(slots).getByText('On sale')).toBeInTheDocument();
        expect(within(slots).getByText('Cancelled')).toBeInTheDocument();
        expect(screen.queryByText(/only you can see this event/)).not.toBeInTheDocument();
    });
});
