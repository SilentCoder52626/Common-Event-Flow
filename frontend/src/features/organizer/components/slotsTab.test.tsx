import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { catalogApi } from '~features/catalog/api/catalogApi';
import { organizerEventsApi } from '../api/organizerEventsApi';
import { organizerProfileApi } from '../api/organizerProfileApi';
import { slotsApi } from '../api/slotsApi';
import { draftEvent, organizerProfile, slot, technology } from '../testing/fixtures';
import type { EventSlot, OrganizerEvent } from '../types';

const URL = '/organizer/events/event-new?tab=slots';
const slotsOnly = (overrides: Partial<OrganizerEvent> = {}): OrganizerEvent =>
    draftEvent({ bookingModel: 'SlotsOnly', capacity: 60, ...overrides });
const live = (overrides: Partial<OrganizerEvent> = {}): OrganizerEvent =>
    slotsOnly({
        status: 'Published',
        publishedAtUtc: '2026-11-26T11:00:00Z',
        nextStatuses: ['Unpublished', 'Cancelled', 'Completed'],
        missingForPublish: [],
        ...overrides,
    });

const open = async (event: OrganizerEvent, slots: EventSlot[]) => {
    vi.spyOn(catalogApi, 'listCategories').mockResolvedValue([technology]);
    vi.spyOn(catalogApi, 'listCurrencies').mockResolvedValue([{ code: 'NPR', decimals: 2 }]);
    vi.spyOn(organizerProfileApi, 'getMine').mockResolvedValue(organizerProfile);
    vi.spyOn(organizerEventsApi, 'get').mockResolvedValue(event);
    const list = vi.spyOn(slotsApi, 'list').mockResolvedValue(slots);
    await renderApp(URL, { signedIn: true });
    await screen.findByRole('heading', { name: event.title, level: 1 });
    return { list };
};

const card = async (name: string): Promise<HTMLElement> => {
    const list = await screen.findByRole('list', { name: 'Time slots' });
    const found = within(list)
        .getAllByRole('listitem')
        .find((li) => within(li).queryByRole('heading', { name }));
    if (!found) throw new Error(`no slot ${name}`);
    return found;
};

afterEach(() => tokenStore.clear());

describe('slots tab', () => {
    it('lists slots with time, place, price and live bookings', async () => {
        await open(live(), [
            slot({ inventory: { reserved: 2, confirmed: 20, available: 3 } }),
            slot({
                id: 'slot-2',
                name: 'Workshop B',
                status: 'Closed',
                room: null,
                hostName: null,
                price: 0,
            }),
        ]);

        const a = await card('Workshop A');
        expect(within(a).getByText(/10:00\s?AM – 12:00\s?PM/)).toBeInTheDocument();
        expect(within(a).getByText('Hall B · Asha Rai')).toBeInTheDocument();
        expect(within(a).getByText('20 booked · 2 held · 3 left of 25')).toBeInTheDocument();
        expect(within(a).getByText(/300\.00/)).toBeInTheDocument();
        const b = await card('Workshop B');
        expect(within(b).getByText('Closed')).toBeInTheDocument();
        expect(within(b).getByText('Free')).toBeInTheDocument();
        expect(within(b).getByRole('button', { name: 'Reopen' })).toBeInTheDocument();
        expect(
            screen.getByText('Slots share the event’s places: 50 of 60 used'),
        ).toBeInTheDocument();
        // Published: cancel instead of delete.
        expect(within(a).getByRole('button', { name: 'Cancel slot' })).toBeInTheDocument();
        expect(within(a).queryByRole('button', { name: 'Delete' })).not.toBeInTheDocument();
    });

    it('adds a priced slot within the event, defaulting to its start', async () => {
        const create = vi
            .spyOn(slotsApi, 'create')
            .mockResolvedValue(slot({ name: 'Morning Yoga' }));
        const { list } = await open(slotsOnly(), []);
        expect(await screen.findByText('No time slots yet')).toBeInTheDocument();
        list.mockResolvedValue([slot({ name: 'Morning Yoga' })]);

        await userEvent.click(screen.getByRole('button', { name: 'Add time slot' }));
        const dialog = screen.getByRole('dialog', { name: 'Add a time slot' });
        expect(within(dialog).getByLabelText(/^starts/i)).toHaveValue('2027-04-10T10:00');
        await userEvent.type(within(dialog).getByLabelText(/^name/i), 'Morning Yoga');
        await userEvent.type(within(dialog).getByLabelText(/^places/i), '15');
        await userEvent.type(within(dialog).getByLabelText(/^price/i), '0');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Add slot' }));

        await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
        expect(create).toHaveBeenCalledWith(
            'event-new',
            expect.objectContaining({
                name: 'Morning Yoga',
                startsAtLocal: '2027-04-10T10:00',
                endsAtLocal: '2027-04-10T11:00',
                capacity: 15,
                price: 0,
                currencyCode: 'NPR',
                status: 'Open',
            }),
        );
        expect(await screen.findByText('“Morning Yoga” added.')).toBeInTheDocument();
    });

    it('asks for no price when tickets set it', async () => {
        await open(draftEvent({ bookingModel: 'TicketsAndSlots' }), []);
        await userEvent.click(await screen.findByRole('button', { name: 'Add time slot' }));
        const dialog = screen.getByRole('dialog');
        expect(within(dialog).queryByLabelText(/^price/i)).not.toBeInTheDocument();
        expect(
            within(dialog).getByText('The price comes from the ticket attendees choose.'),
        ).toBeInTheDocument();
    });

    it('refuses a slot outside the event before sending it', async () => {
        const create = vi.spyOn(slotsApi, 'create');
        await open(slotsOnly(), []);
        await userEvent.click(await screen.findByRole('button', { name: 'Add time slot' }));
        const dialog = screen.getByRole('dialog');
        await userEvent.type(within(dialog).getByLabelText(/^name/i), 'Late session');
        await userEvent.type(within(dialog).getByLabelText(/^places/i), '10');
        await userEvent.type(within(dialog).getByLabelText(/^price/i), '100');
        await userEvent.clear(within(dialog).getByLabelText(/^ends/i));
        await userEvent.type(within(dialog).getByLabelText(/^ends/i), '2027-04-10T17:00');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Add slot' }));

        expect(
            await within(dialog).findByText('The slot must fall within the event’s start and end'),
        ).toBeInTheDocument();
        expect(create).not.toHaveBeenCalled();
    });

    it('closes a slot and reopens it with its version', async () => {
        const close = vi
            .spyOn(slotsApi, 'close')
            .mockResolvedValue(slot({ status: 'Closed', version: 's2' }));
        const update = vi.spyOn(slotsApi, 'update').mockResolvedValue(slot({ version: 's3' }));
        const { list } = await open(live(), [slot()]);

        list.mockResolvedValueOnce([slot({ status: 'Closed', version: 's2' })]);
        await userEvent.click(
            within(await card('Workshop A')).getByRole('button', { name: 'Close' }),
        );
        expect(await screen.findByText('“Workshop A” closed to new bookings.')).toBeInTheDocument();
        expect(close).toHaveBeenCalledWith('event-new', 'slot-1');

        list.mockResolvedValueOnce([slot({ version: 's3' })]);
        await userEvent.click(
            await within(await card('Workshop A')).findByRole('button', { name: 'Reopen' }),
        );
        expect(await screen.findByText('“Workshop A” reopened.')).toBeInTheDocument();
        expect(update).toHaveBeenCalledWith(
            'event-new',
            'slot-1',
            expect.objectContaining({ status: 'Open', capacity: 25 }),
            's2',
        );
    });

    it('cancels a slot of a published event with a reason', async () => {
        const cancel = vi.spyOn(slotsApi, 'cancel').mockResolvedValue(
            slot({
                status: 'Cancelled',
                cancellationReason: 'The trainer is unwell this week.',
            }),
        );
        const { list } = await open(live(), [slot()]);
        list.mockResolvedValue([
            slot({ status: 'Cancelled', cancellationReason: 'The trainer is unwell this week.' }),
        ]);

        await userEvent.click(
            within(await card('Workshop A')).getByRole('button', { name: 'Cancel slot' }),
        );
        const dialog = screen.getByRole('dialog', { name: 'Cancel “Workshop A”?' });
        await userEvent.type(
            within(dialog).getByLabelText(/reason for attendees/i),
            'The trainer is unwell this week.',
        );
        await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel slot' }));

        const a = await card('Workshop A');
        expect(
            await within(a).findByText('Cancelled: The trainer is unwell this week.'),
        ).toBeInTheDocument();
        expect(within(a).queryByRole('button')).not.toBeInTheDocument();
        expect(cancel).toHaveBeenCalledWith(
            'event-new',
            'slot-1',
            'The trainer is unwell this week.',
        );
    });

    it('shows the server’s refusal when a capacity cut meets new bookings', async () => {
        vi.spyOn(slotsApi, 'update').mockRejectedValue(
            new ApiError({
                status: 409,
                code: 'CAPACITY_BELOW_BOOKED',
                message: 'Too low.',
                fieldErrors: {
                    capacity: ['At least 18: that many places are already booked or held.'],
                },
            }),
        );
        await open(live(), [slot({ inventory: { reserved: 0, confirmed: 15, available: 10 } })]);

        await userEvent.click(
            within(await card('Workshop A')).getByRole('button', { name: 'Edit' }),
        );
        const dialog = screen.getByRole('dialog', { name: 'Edit “Workshop A”' });
        await userEvent.clear(within(dialog).getByLabelText(/^places/i));
        await userEvent.type(within(dialog).getByLabelText(/^places/i), '16');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Save slot' }));

        expect(
            await within(dialog).findByText(
                'At least 18: that many places are already booked or held.',
            ),
        ).toBeInTheDocument();
    });

    it('explains independent sessions and ticket-only events', async () => {
        await open(slotsOnly({ slotCapacityPolicy: 'IndependentSessions', capacity: null }), [
            slot(),
        ]);
        expect(
            await screen.findByText('Each slot has its own places (independent sessions).'),
        ).toBeInTheDocument();
    });

    it('says ticket-only events have no slots', async () => {
        await open(draftEvent(), []);
        expect(
            await screen.findByText(/booked by ticket only, so it has no time slots/),
        ).toBeInTheDocument();
    });
});
