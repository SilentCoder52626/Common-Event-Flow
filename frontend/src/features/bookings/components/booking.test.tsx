import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { serverClock } from '@/lib/serverClock';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { eventsApi } from '~features/events/api/eventsApi';
import { availability, publicEvent } from '~features/events/testing/fixtures';
import { paymentsApi } from '~features/payments/api/paymentsApi';
import { methods } from '~features/payments/testing/fixtures';
import { bookingsApi } from '../api/bookingsApi';
import { bookingDetail, bookingSummary, generalId, quote } from '../testing/fixtures';
import type { PublicAttendeeForm } from '../types';

const slug = 'kathmandu-design-sprint-ab12cd';
const vipId = '0b6c1f0a-1d1e-4c51-9a01-0000000000a2';
const linesParam = `${generalId}..2`;

/** The event page's live data with real-looking ids: General on sale (max 4), VIP sold out. */
const liveAvailability = () => {
    const base = availability();
    const [general, vip] = base.tickets;
    if (!general || !vip) throw new Error('fixture has two tickets');
    return availability({
        tickets: [
            { ...general, id: generalId, maxPerOrder: 4 },
            { ...vip, id: vipId },
        ],
    });
};

const form = (overrides: Partial<PublicAttendeeForm> = {}): PublicAttendeeForm => ({
    attendeeDetails: 'BookerOnly',
    questions: [],
    ...overrides,
});

const openCheckout = async (attendeeForm: PublicAttendeeForm, quantity = 2) => {
    vi.spyOn(eventsApi, 'getBySlug').mockResolvedValue(publicEvent());
    vi.spyOn(bookingsApi, 'getAttendeeForm').mockResolvedValue(attendeeForm);
    vi.spyOn(bookingsApi, 'quote').mockResolvedValue(
        quote({
            lines: [
                {
                    ticketTypeId: generalId,
                    eventSlotId: null,
                    description: 'General',
                    unitPrice: 0,
                    quantity,
                    lineTotal: 0,
                },
            ],
            subtotal: 0,
            totalAmount: 0,
            paymentRequired: false,
        }),
    );
    const result = await renderApp(`/checkout/${slug}?lines=${generalId}..${quantity}`, {
        signedIn: true,
    });
    await screen.findByRole('heading', { level: 1, name: 'Book Kathmandu Design Sprint' });
    return result;
};

afterEach(() => {
    tokenStore.clear();
    serverClock.reset();
});

describe('choosing places on the event page', () => {
    it('steps within the limits, prices on the server and continues to checkout', async () => {
        vi.spyOn(eventsApi, 'getBySlug').mockResolvedValue(publicEvent());
        vi.spyOn(eventsApi, 'getAvailability').mockResolvedValue(liveAvailability());
        const priced = vi.spyOn(bookingsApi, 'quote').mockResolvedValue(quote());
        const { router } = await renderApp(`/events/${slug}`, { signedIn: true });
        const panel = await screen.findByRole('complementary', { name: 'Booking' });
        const more = await within(panel).findByRole('button', { name: 'One more General' });

        await userEvent.click(more);
        await userEvent.click(more);

        expect(
            within(panel).getByRole('group', { name: 'General: number of places' }),
        ).toHaveTextContent('2');
        expect(await within(panel).findByText('NPR 1,000.00')).toBeInTheDocument();
        expect(within(panel).getByText('2 places')).toBeInTheDocument();
        expect(priced).toHaveBeenLastCalledWith('evt-1', [
            { ticketTypeId: generalId, eventSlotId: null, quantity: 2 },
        ]);
        expect(within(panel).getByRole('button', { name: 'One more VIP' })).toBeDisabled();

        await userEvent.click(within(panel).getByRole('button', { name: 'Continue' }));
        await waitFor(() => expect(router.state.location.pathname).toBe(`/checkout/${slug}`));
        expect(router.state.location.search).toEqual({ lines: linesParam });
    });

    it('sends visitors to sign in first and keeps their selection', async () => {
        vi.spyOn(eventsApi, 'getBySlug').mockResolvedValue(publicEvent());
        vi.spyOn(eventsApi, 'getAvailability').mockResolvedValue(liveAvailability());
        vi.spyOn(bookingsApi, 'quote').mockResolvedValue(quote({ totalAmount: 500 }));
        const { router } = await renderApp(`/events/${slug}`);
        const panel = await screen.findByRole('complementary', { name: 'Booking' });

        await userEvent.click(
            await within(panel).findByRole('button', { name: 'One more General' }),
        );
        await userEvent.click(within(panel).getByRole('button', { name: 'Continue' }));

        await waitFor(() => expect(router.state.location.pathname).toBe('/login'));
        expect(String(router.state.location.search.redirect)).toContain(`/checkout/${slug}`);
    });
});

describe('checkout', () => {
    it('books in the booker’s name with one request key and opens the booking', async () => {
        const create = vi.spyOn(bookingsApi, 'create').mockResolvedValue(bookingDetail().booking);
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(bookingDetail());
        const { router } = await openCheckout(form());

        expect(
            screen.getByText(/All 2 places are booked in your name, Asha Rai/),
        ).toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: 'Book 2 places' }));

        await waitFor(() => expect(router.state.location.pathname).toBe('/bookings/booking-1'));
        expect(create).toHaveBeenCalledWith(
            {
                eventId: 'evt-1',
                lines: [{ ticketTypeId: generalId, eventSlotId: null, quantity: 2 }],
                attendees: [],
            },
            expect.stringMatching(/^[0-9a-f-]{36}$/),
        );
        expect(await screen.findByText('Booked.')).toBeInTheDocument();
    });

    it('asks for each attendee and their answers, and checks them before sending', async () => {
        const create = vi.spyOn(bookingsApi, 'create').mockResolvedValue(bookingDetail().booking);
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(bookingDetail());
        await openCheckout(
            form({
                attendeeDetails: 'EveryAttendee',
                questions: [
                    {
                        id: 'size',
                        label: 'T-shirt size',
                        helpText: null,
                        type: 'SingleChoice',
                        isRequired: true,
                        options: ['S', 'M', 'L'],
                        minValue: null,
                        maxValue: null,
                    },
                ],
            }),
        );

        const second = await screen.findByRole('group', { name: 'Attendee 2, General' });
        expect(screen.getAllByRole('textbox', { name: 'Full name' })[0]).toHaveValue('Asha Rai');
        await userEvent.click(screen.getByRole('button', { name: 'Book 2 places' }));

        expect(
            await within(second).findByText('Enter the attendee’s full name.'),
        ).toBeInTheDocument();
        expect(screen.getAllByText('Please answer this question.')).toHaveLength(2);
        expect(create).not.toHaveBeenCalled();

        await userEvent.type(
            within(second).getByRole('textbox', { name: 'Full name' }),
            'Bikash Thapa',
        );
        await userEvent.type(
            within(second).getByRole('textbox', { name: 'Email' }),
            'bikash@example.com',
        );
        for (const group of screen.getAllByRole('radiogroup', { name: 'T-shirt size' })) {
            await userEvent.click(within(group).getByRole('radio', { name: 'M' }));
        }
        await userEvent.click(screen.getByRole('button', { name: 'Book 2 places' }));

        await waitFor(() => expect(create).toHaveBeenCalled());
        expect(create.mock.calls[0]?.[0].attendees).toEqual([
            {
                lineIndex: 0,
                fullName: 'Asha Rai',
                email: 'asha@example.com',
                phone: undefined,
                answers: [{ questionId: 'size', value: 'M' }],
            },
            {
                lineIndex: 0,
                fullName: 'Bikash Thapa',
                email: 'bikash@example.com',
                phone: undefined,
                answers: [{ questionId: 'size', value: 'M' }],
            },
        ]);
    });

    it('shows the server’s reasons: on the field when it is about an attendee, above the form otherwise', async () => {
        const create = vi.spyOn(bookingsApi, 'create').mockRejectedValueOnce(
            new ApiError({
                status: 422,
                code: 'BOOKING_LIMIT_EXCEEDED',
                message: 'This booking is outside the quantity limits.',
                fieldErrors: { 'lines[0].quantity': ['General: book at most 4 per order.'] },
            }),
        );
        await openCheckout(form({ attendeeDetails: 'EveryAttendee' }), 1);

        await userEvent.click(screen.getByRole('button', { name: 'Book 1 place' }));

        expect(await screen.findByRole('alert')).toHaveTextContent(
            'This booking is outside the quantity limits.',
        );
        expect(screen.getByText('General: book at most 4 per order.')).toBeInTheDocument();
        expect(
            within(screen.getByRole('alert')).getByRole('link', { name: 'Change selection' }),
        ).toHaveAttribute('href', `/events/${slug}`);

        create.mockRejectedValueOnce(
            new ApiError({
                status: 400,
                code: 'VALIDATION_FAILED',
                message: 'Some attendee details are missing or invalid.',
                fieldErrors: { 'attendees[0].email': ['Enter a valid email address.'] },
            }),
        );
        await userEvent.click(screen.getByRole('button', { name: 'Book 1 place' }));
        expect(await screen.findByText('Enter a valid email address.')).toBeInTheDocument();
        expect(create.mock.calls[1]?.[1]).toBe(create.mock.calls[0]?.[1]);
    });

    it('explains an empty selection', async () => {
        await renderApp(`/checkout/${slug}`, { signedIn: true });

        expect(
            await screen.findByRole('heading', { name: 'Nothing selected' }),
        ).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Back to the event' })).toHaveAttribute(
            'href',
            `/events/${slug}`,
        );
    });
});

describe('a booking', () => {
    it('leads with the ticket and shows join details once confirmed', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(bookingDetail());

        await renderApp('/bookings/booking-1', { signedIn: true });

        const ticket = await screen.findByRole('region', { name: 'Your ticket' });
        expect(within(ticket).getByText('EF-7K3M-9QX2')).toBeInTheDocument();
        expect(
            within(ticket).getByRole('heading', { level: 1, name: 'Kathmandu Design Sprint' }),
        ).toBeInTheDocument();
        expect(screen.getByText('You are booked.')).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Join online (Zoom)' })).toHaveAttribute(
            'href',
            'https://zoom.us/j/555',
        );
        expect(screen.getByText('Diet: Vegan, Vegetarian')).toBeInTheDocument();
        expect(screen.getByText('Booked')).toBeInTheDocument();
    });

    it('counts down an unpaid hold by the server’s clock', async () => {
        serverClock.observe(new Date(Date.now() + 60_000).toUTCString()); // the device runs a minute slow
        const expires = new Date(Date.now() + 60_000 + 10 * 60_000).toISOString();
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(
            bookingDetail(
                {
                    status: 'PendingPayment',
                    paymentRequired: true,
                    totalAmount: 1000,
                    expiresAtUtc: expires,
                },
                { event: { ...bookingDetail().event, online: null } },
            ),
        );

        vi.spyOn(paymentsApi, 'methods').mockResolvedValue(methods());

        await renderApp('/bookings/booking-1', { signedIn: true });

        // Ten minutes by the server's clock (the device's own clock would say eleven).
        expect(await screen.findByRole('timer')).toHaveTextContent(/^(10:0\d|9:5\d)$/);
        expect(await screen.findByRole('button', { name: /^Pay NPR/ })).toBeEnabled();
    });

    it('cancels after confirming, with an optional reason', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(bookingDetail());
        const cancel = vi.spyOn(bookingsApi, 'cancel').mockResolvedValue(
            bookingDetail(
                { status: 'Cancelled' },
                {
                    policy: { ...bookingDetail().policy, canCancelNow: false },
                    cancelledAtUtc: '2027-03-02T04:00:00Z',
                    cancellationReason: 'Changed plans',
                },
            ),
        );
        await renderApp('/bookings/booking-1', { signedIn: true });

        await userEvent.click(await screen.findByRole('button', { name: 'Cancel booking' }));
        const dialog = await screen.findByRole('dialog', { name: 'Cancel booking EF-7K3M-9QX2?' });
        expect(dialog).toHaveTextContent('without a refund');
        await userEvent.type(
            within(dialog).getByRole('textbox', { name: 'Reason (optional)' }),
            'Changed plans',
        );
        await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel booking' }));

        expect(await screen.findByText('Booking cancelled.')).toBeInTheDocument();
        expect(cancel).toHaveBeenCalledWith('booking-1', 'Changed plans');
        expect(
            screen.getByText(/This booking was cancelled on .*Reason: Changed plans/),
        ).toBeInTheDocument();
        await waitFor(() =>
            expect(
                screen.queryByRole('button', { name: 'Cancel booking' }),
            ).not.toBeInTheDocument(),
        );
    });
});

describe('my bookings', () => {
    it('lists bookings with their date, status and number', async () => {
        vi.spyOn(bookingsApi, 'list').mockResolvedValue({
            items: [
                bookingSummary(),
                bookingSummary({
                    id: 'booking-2',
                    bookingNumber: 'EF-AAAA-BBBB',
                    status: 'PendingPayment',
                    totalAmount: 1500,
                    places: 3,
                }),
            ],
            page: 1,
            pageSize: 10,
            totalCount: 2,
            totalPages: 1,
            hasNextPage: false,
        });

        await renderApp('/bookings', { signedIn: true });

        const list = await screen.findByRole('list', { name: 'Your bookings' });
        const rows = within(list).getAllByRole('link');
        expect(rows[0]).toHaveAttribute('href', '/bookings/booking-1');
        expect(rows[1]).toHaveTextContent('3 places, NPR 1,500.00. Booking EF-AAAA-BBBB');
        expect(within(rows[1] as HTMLElement).getByText('Awaiting payment')).toBeInTheDocument();
    });

    it('invites a first booking when there are none, and is in the account menu', async () => {
        vi.spyOn(bookingsApi, 'list').mockResolvedValue({
            items: [],
            page: 1,
            pageSize: 10,
            totalCount: 0,
            totalPages: 0,
            hasNextPage: false,
        });

        await renderApp('/bookings', { signedIn: true });

        expect(await screen.findByText('No bookings yet')).toBeInTheDocument();
        expect(
            within(screen.getByRole('main')).getByRole('link', { name: 'Explore events' }),
        ).toHaveAttribute('href', '/events');
        await userEvent.click(screen.getByRole('button', { name: /Account menu/ }));
        expect(screen.getByRole('menuitem', { name: 'My bookings' })).toHaveAttribute(
            'href',
            '/bookings',
        );
    });
});
