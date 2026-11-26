import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { catalogApi } from '~features/catalog/api/catalogApi';
import { organizerEventsApi } from '../api/organizerEventsApi';
import { organizerProfileApi } from '../api/organizerProfileApi';
import { ticketsApi } from '../api/ticketsApi';
import { draftEvent, organizerProfile, technology, ticket } from '../testing/fixtures';
import type { OrganizerEvent, TicketType } from '../types';

const URL = '/organizer/events/event-new?tab=tickets';
const published = (): OrganizerEvent =>
    draftEvent({
        status: 'Published',
        publishedAtUtc: '2026-11-26T11:00:00Z',
        nextStatuses: ['Unpublished', 'Cancelled', 'Completed'],
        missingForPublish: [],
        capacity: 120,
    });

const open = async (event: OrganizerEvent, tickets: TicketType[]) => {
    vi.spyOn(catalogApi, 'listCategories').mockResolvedValue([technology]);
    vi.spyOn(catalogApi, 'listCurrencies').mockResolvedValue([
        { code: 'NPR', decimals: 2 },
        { code: 'USD', decimals: 2 },
    ]);
    vi.spyOn(organizerProfileApi, 'getMine').mockResolvedValue(organizerProfile);
    const get = vi.spyOn(organizerEventsApi, 'get').mockResolvedValue(event);
    const list = vi.spyOn(ticketsApi, 'list').mockResolvedValue(tickets);
    await renderApp(URL, { signedIn: true });
    await screen.findByRole('heading', { name: event.title, level: 1 });
    return { get, list };
};

const field = (dialog: HTMLElement, label: RegExp): HTMLElement =>
    within(dialog).getByLabelText(label);

afterEach(() => tokenStore.clear());

describe('tickets tab', () => {
    it('shows each ticket with its price, status and live sales', async () => {
        await open(published(), [
            ticket({ inventory: { reserved: 3, confirmed: 12, available: 35 } }),
            ticket({
                id: 'ticket-2',
                name: 'Speaker Pass',
                price: 0,
                isFree: true,
                isComplimentary: true,
                status: 'Hidden',
                allocatedQuantity: 10,
                salesEndAt: null,
                inventory: { reserved: 0, confirmed: 2, available: 8 },
            }),
        ]);

        const list = await screen.findByRole('list', { name: 'Ticket types' });
        const [early, speaker] = within(list).getAllByRole('listitem');
        if (!early || !speaker) throw new Error('expected two tickets');
        expect(within(early).getByText(/1,500|500\.00/)).toBeInTheDocument();
        expect(within(early).getByText('12 sold · 3 held · 35 left of 50')).toBeInTheDocument();
        expect(within(early).getByText('On sale')).toBeInTheDocument();
        expect(within(early).getByText(/On sale until .*2027/)).toBeInTheDocument();
        expect(
            within(early).getByRole('progressbar', { name: /15 of 50 places taken/ }),
        ).toBeInTheDocument();
        expect(within(speaker).getByText('Complimentary')).toBeInTheDocument();
        expect(within(speaker).getByText('Hidden')).toBeInTheDocument();
        expect(screen.getByText('60 of 120 event places allocated to tickets')).toBeInTheDocument();
        expect(within(early).queryByRole('button', { name: 'Delete' })).not.toBeInTheDocument();
    });

    it('invites adding the first ticket', async () => {
        await open(draftEvent(), []);
        expect(await screen.findByText('No ticket types yet')).toBeInTheDocument();
    });

    it('adds a ticket in the event’s currency and refreshes the checklist', async () => {
        const create = vi
            .spyOn(ticketsApi, 'create')
            .mockResolvedValue(ticket({ name: 'General' }));
        const { get, list } = await open(draftEvent(), []);
        list.mockResolvedValue([ticket({ name: 'General' })]);
        get.mockResolvedValue(draftEvent({ missingForPublish: ['Add the venue.'] }));

        await userEvent.click(await screen.findByRole('button', { name: 'Add ticket type' }));
        const dialog = screen.getByRole('dialog', { name: 'Add a ticket type' });
        await userEvent.type(field(dialog, /^name/i), 'General');
        await userEvent.type(field(dialog, /^price/i), '1000');
        await userEvent.type(field(dialog, /quantity available/i), '80');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Add ticket' }));

        await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
        expect(create).toHaveBeenCalledWith('event-new', {
            name: 'General',
            description: null,
            price: 1000,
            currencyCode: 'NPR',
            allocatedQuantity: 80,
            minPerOrder: null,
            maxPerOrder: null,
            salesStartAtLocal: null,
            salesEndAtLocal: null,
            status: 'Active',
            isComplimentary: false,
        });
        expect(await screen.findByText('“General” added.')).toBeInTheDocument();
        await waitFor(() =>
            expect(
                within(
                    screen.getByRole('list', { name: 'Still needed before publishing' }),
                ).getAllByRole('listitem'),
            ).toHaveLength(1),
        );
    });

    it('checks the price against the currency before saving', async () => {
        const create = vi.spyOn(ticketsApi, 'create');
        await open(draftEvent(), []);

        await userEvent.click(await screen.findByRole('button', { name: 'Add ticket type' }));
        const dialog = screen.getByRole('dialog');
        await userEvent.type(field(dialog, /^name/i), 'General');
        await userEvent.type(field(dialog, /^price/i), '9.999');
        await userEvent.type(field(dialog, /quantity available/i), '80');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Add ticket' }));

        expect(await within(dialog).findByText('At most 2 decimal places')).toBeInTheDocument();
        expect(create).not.toHaveBeenCalled();
    });

    it('locks the currency to the one the event already uses', async () => {
        await open(draftEvent(), [ticket()]);
        await userEvent.click(await screen.findByRole('button', { name: 'Add ticket type' }));

        const currency = within(screen.getByRole('dialog')).getByRole('combobox', {
            name: /currency/i,
        });
        expect(currency).toHaveAttribute('aria-disabled', 'true');
        expect(currency).toHaveTextContent('NPR');
    });

    it('edits with the ticket’s version and explains a cut below what is booked', async () => {
        const booked = ticket({ inventory: { reserved: 10, confirmed: 30, available: 10 } });
        const update = vi.spyOn(ticketsApi, 'update').mockRejectedValue(
            new ApiError({
                status: 409,
                code: 'CAPACITY_BELOW_BOOKED',
                message: '40 place(s) of this ticket are already booked or held.',
                fieldErrors: {
                    allocatedQuantity: [
                        'At least 42: that many places are already booked or held.',
                    ],
                },
            }),
        );
        await open(published(), [booked]);

        await userEvent.click(await screen.findByRole('button', { name: 'Edit' }));
        const dialog = screen.getByRole('dialog', { name: 'Edit “Early Bird”' });
        const quantity = field(dialog, /quantity available/i);
        expect(
            within(dialog).getByText('40 already booked or held; it cannot go below that.'),
        ).toBeInTheDocument();

        await userEvent.clear(quantity);
        await userEvent.type(quantity, '39');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Save ticket' }));
        expect(
            await within(dialog).findByText(
                'At least 40: that many places are already booked or held',
            ),
        ).toBeInTheDocument();
        expect(update).not.toHaveBeenCalled();

        // Bookings arrived meanwhile: the server's answer is shown on the field.
        await userEvent.clear(quantity);
        await userEvent.type(quantity, '41');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Save ticket' }));
        expect(
            await within(dialog).findByText(
                'At least 42: that many places are already booked or held.',
            ),
        ).toBeInTheDocument();
        expect(update).toHaveBeenCalledWith(
            'event-new',
            'ticket-1',
            expect.objectContaining({ allocatedQuantity: 41 }),
            't1',
        );
    });

    it('offers the latest version when the ticket changed elsewhere', async () => {
        const update = vi
            .spyOn(ticketsApi, 'update')
            .mockRejectedValueOnce(
                new ApiError({ status: 409, code: 'STALE_VERSION', message: 'Changed.' }),
            )
            .mockResolvedValueOnce(ticket({ price: 450, version: 't3' }));
        const { list } = await open(draftEvent(), [ticket()]);
        list.mockResolvedValue([ticket({ name: 'Early Bird (renamed)', version: 't2' })]);

        await userEvent.click(await screen.findByRole('button', { name: 'Edit' }));
        const dialog = screen.getByRole('dialog');
        await userEvent.clear(field(dialog, /^price/i));
        await userEvent.type(field(dialog, /^price/i), '450');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Save ticket' }));
        await userEvent.click(await within(dialog).findByRole('button', { name: 'Load latest' }));

        await waitFor(() => expect(field(dialog, /^name/i)).toHaveValue('Early Bird (renamed)'));
        await userEvent.clear(field(dialog, /^price/i));
        await userEvent.type(field(dialog, /^price/i), '450');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Save ticket' }));

        await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
        expect(update.mock.calls[1]?.[3]).toBe('t2');
    });

    it('deletes a ticket of a never-published event after confirming', async () => {
        const remove = vi.spyOn(ticketsApi, 'remove').mockResolvedValue();
        const { list } = await open(draftEvent(), [ticket()]);
        list.mockResolvedValue([]);

        await userEvent.click(await screen.findByRole('button', { name: 'Delete' }));
        await userEvent.click(
            within(screen.getByRole('dialog', { name: 'Delete “Early Bird”?' })).getByRole(
                'button',
                { name: 'Delete' },
            ),
        );

        expect(await screen.findByText('No ticket types yet')).toBeInTheDocument();
        expect(remove).toHaveBeenCalledWith('event-new', 'ticket-1');
    });

    it('explains that slot-only events have no tickets', async () => {
        await open(draftEvent({ bookingModel: 'SlotsOnly' }), []);
        expect(
            await screen.findByText(/booked by time slot, so it has no tickets/),
        ).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Add ticket type' })).not.toBeInTheDocument();
    });

    it('is read-only once the event is cancelled', async () => {
        await open(
            draftEvent({
                status: 'Cancelled',
                nextStatuses: [],
                cancellationReason: 'Venue flooded.',
            }),
            [ticket()],
        );
        await screen.findByRole('list', { name: 'Ticket types' });
        expect(screen.queryByRole('button', { name: 'Add ticket type' })).not.toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Edit' })).not.toBeInTheDocument();
    });
});
