import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { adminApi } from './api/adminApi';
import {
    adminBooking,
    adminEvent,
    adminPayment,
    adminRefund,
    adminUser,
    auditEntry,
    bookingDetail,
    kiran,
    noExceptions,
    page,
    paymentDetail,
    settings,
    userDetail,
} from './testing/fixtures';

afterEach(() => tokenStore.clear());

const open = (url: string) => renderApp(url, { signedIn: true, user: adminUser });
const reason = 'Reported as a scam by three attendees.';

describe('the admin frame', () => {
    it('lists every admin page by job, marking the current one', async () => {
        vi.spyOn(adminApi, 'listUsers').mockResolvedValue(page([kiran]));
        await open('/admin/users');
        await screen.findByRole('heading', { level: 1, name: 'Accounts' });

        const nav = screen.getByRole('navigation', { name: 'Administration' });
        const links = within(nav)
            .getAllByRole('link')
            .map((l) => l.textContent);
        expect(links).toEqual([
            'Payments and refunds',
            'Accounts',
            'Events',
            'Bookings',
            'Payments',
            'Categories',
            'Settings',
            'Audit log',
        ]);
        expect(within(nav).getByRole('link', { name: 'Accounts' })).toHaveAttribute(
            'aria-current',
            'page',
        );
    });
});

describe('what needs attention', () => {
    it('says so when nothing does', async () => {
        vi.spyOn(adminApi, 'paymentExceptions').mockResolvedValue(noExceptions);
        await open('/admin/attention');

        expect(await screen.findByText(/Every payment is settled/)).toBeInTheDocument();
        expect(screen.getByRole('status')).toHaveTextContent('Nothing needs attention.');
    });

    it('groups problems by what to do, each linking to its payment', async () => {
        vi.spyOn(adminApi, 'paymentExceptions').mockResolvedValue({
            ...noExceptions,
            needsDecision: [adminPayment({ status: 'ReconciliationRequired' })],
            failedRefunds: [adminRefund({ status: 'Failed', failureMessage: 'Provider refused.' })],
        });
        await open('/admin/attention');

        const decide = await screen.findByRole('table', { name: 'Decide what to do' });
        expect(within(decide).getByRole('link', { name: 'PAY-4F7Q2M8K' })).toHaveAttribute(
            'href',
            `/admin/payments/${adminPayment().id}`,
        );
        expect(within(decide).getByText('Needs a decision')).toBeInTheDocument();
        expect(
            screen.getByRole('heading', { name: 'Refunds that failed (1)' }),
        ).toBeInTheDocument();
        expect(screen.getByText('Provider refused.')).toBeInTheDocument();
        expect(screen.queryByRole('heading', { name: /Slow refunds/ })).not.toBeInTheDocument();
        expect(screen.getByRole('status')).toHaveTextContent('2 items need attention.');
    });
});

describe('accounts', () => {
    it('filters by status through the address', async () => {
        const list = vi.spyOn(adminApi, 'listUsers').mockResolvedValue(page([kiran]));
        const { router } = await open('/admin/users?q=kiran');
        await screen.findByRole('table', { name: 'Accounts' });
        expect(list).toHaveBeenLastCalledWith({ search: 'kiran' }, 1);

        await userEvent.click(screen.getByRole('combobox', { name: 'Status' }));
        await userEvent.click(await screen.findByRole('option', { name: 'Suspended' }));

        await waitFor(() =>
            expect(list).toHaveBeenLastCalledWith({ search: 'kiran', status: 'Suspended' }, 1),
        );
        expect(router.state.location.search).toEqual({ q: 'kiran', status: 'Suspended' });
    });

    it('suspends an account only with a real reason', async () => {
        vi.spyOn(adminApi, 'getUser').mockResolvedValue(userDetail());
        const suspend = vi.spyOn(adminApi, 'setUserStatus').mockResolvedValue(
            userDetail({
                user: { ...kiran, status: 'Suspended' },
                activeSessions: 0,
                statusHistory: [
                    {
                        action: 'user.suspended',
                        reason,
                        atUtc: '2026-12-02T08:00:00Z',
                        byUserId: adminUser.id,
                        byName: 'Asha Rai',
                        role: null,
                    },
                ],
            }),
        );
        await open(`/admin/users/${kiran.id}`);

        await userEvent.click(await screen.findByRole('button', { name: 'Suspend account' }));
        const dialog = screen.getByRole('dialog', { name: 'Suspend Kiran Shrestha?' });
        expect(dialog).toHaveTextContent('signed out everywhere');
        await userEvent.type(within(dialog).getByRole('textbox', { name: 'Reason' }), 'spam');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Suspend account' }));
        expect(await within(dialog).findByText(/At least 10 characters/)).toBeInTheDocument();
        expect(suspend).not.toHaveBeenCalled();

        await userEvent.clear(within(dialog).getByRole('textbox', { name: 'Reason' }));
        await userEvent.type(within(dialog).getByRole('textbox', { name: 'Reason' }), reason);
        await userEvent.click(within(dialog).getByRole('button', { name: 'Suspend account' }));

        await waitFor(() => expect(suspend).toHaveBeenCalledWith(kiran.id, 'Suspended', reason));
        expect(await screen.findByText('Kiran Shrestha is suspended.')).toBeInTheDocument();
        expect(
            await screen.findByRole('button', { name: 'Reinstate account' }),
        ).toBeInTheDocument();
        expect(screen.getByText(reason)).toBeInTheDocument();
    });

    it('does not offer to suspend an administrator or yourself', async () => {
        vi.spyOn(adminApi, 'getUser').mockResolvedValue(
            userDetail({ user: { ...kiran, role: 'Admin' } }),
        );
        await open(`/admin/users/${kiran.id}`);
        expect(
            await screen.findByText(
                'Only a super administrator can suspend or reinstate an administrator.',
            ),
        ).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Suspend account' })).not.toBeInTheDocument();
    });

    it('links to their bookings, events and actions', async () => {
        vi.spyOn(adminApi, 'getUser').mockResolvedValue(userDetail());
        await open(`/admin/users/${kiran.id}`);

        expect(await screen.findByRole('link', { name: '3 bookings' })).toHaveAttribute(
            'href',
            '/admin/bookings?q=kiran%40example.com',
        );
        expect(screen.getByRole('link', { name: '2 events' })).toHaveAttribute(
            'href',
            '/admin/events?q=kiran%40example.com',
        );
        expect(
            screen.getByRole('link', { name: 'Their actions in the audit log' }),
        ).toHaveAttribute('href', `/admin/audit-log?actor=${kiran.id}`);
    });
});

describe('events', () => {
    it('moderates an event with a reason the organizer is sent', async () => {
        vi.spyOn(adminApi, 'listEvents').mockResolvedValue(
            page([
                adminEvent(),
                adminEvent({ id: 'draft-1', title: 'Draft idea', status: 'Draft' }),
            ]),
        );
        const moderate = vi
            .spyOn(adminApi, 'moderateEvent')
            .mockResolvedValue(adminEvent({ moderation: 'Suspended', moderationReason: reason }));
        await open('/admin/events');
        const table = await screen.findByRole('table', { name: 'Events' });

        expect(
            within(table).queryByRole('button', { name: 'Moderate Draft idea' }),
        ).not.toBeInTheDocument();
        await userEvent.click(
            within(table).getByRole('button', { name: 'Moderate Kathmandu Design Sprint' }),
        );
        expect(screen.getAllByRole('menuitem').map((m) => m.textContent)).toEqual([
            'Hide from search',
            'Suspend',
            'Remove event',
        ]);
        await userEvent.click(screen.getByRole('menuitem', { name: 'Suspend' }));
        const dialog = screen.getByRole('dialog', { name: 'Suspend: Kathmandu Design Sprint' });
        expect(dialog).toHaveTextContent('stops taking bookings');
        expect(dialog).toHaveTextContent('The organizer is sent it');
        await userEvent.type(within(dialog).getByRole('textbox', { name: 'Reason' }), reason);
        await userEvent.click(within(dialog).getByRole('button', { name: 'Suspend' }));

        await waitFor(() =>
            expect(moderate).toHaveBeenCalledWith(adminEvent().id, 'Suspend', reason),
        );
        expect(
            await screen.findByText('Kathmandu Design Sprint is suspended.'),
        ).toBeInTheDocument();
    });

    it("links an event's confirmed places to its bookings", async () => {
        vi.spyOn(adminApi, 'listEvents').mockResolvedValue(page([adminEvent()]));
        await open('/admin/events');
        expect(await screen.findByRole('link', { name: /12 confirmed places/ })).toHaveAttribute(
            'href',
            `/admin/bookings?event=${adminEvent().id}`,
        );
        expect(screen.getByText(/Starts Mar 20, 2027/)).toBeInTheDocument();
    });
});

describe('bookings', () => {
    it('finds bookings, and drops the event filter on request', async () => {
        const list = vi.spyOn(adminApi, 'listBookings').mockResolvedValue(page([adminBooking()]));
        await open(`/admin/bookings?event=${adminEvent().id}`);

        const table = await screen.findByRole('table', { name: 'Bookings' });
        expect(list).toHaveBeenLastCalledWith({ eventId: adminEvent().id }, 1);
        expect(within(table).getByRole('link', { name: 'EF-7K2M-9Q4X' })).toBeInTheDocument();
        await userEvent.type(
            screen.getByRole('textbox', { name: 'Booking number, booker or event' }),
            'ef7k2m9q4x',
        );
        await userEvent.click(screen.getByRole('button', { name: 'Search' }));
        await waitFor(() =>
            expect(list).toHaveBeenLastCalledWith(
                { search: 'ef7k2m9q4x', eventId: adminEvent().id },
                1,
            ),
        );

        await userEvent.click(
            within(screen.getByRole('button', { name: 'Only one event' })).getByTestId(
                'CancelIcon',
            ),
        );
        await waitFor(() => expect(list).toHaveBeenLastCalledWith({ search: 'ef7k2m9q4x' }, 1));
    });

    it('says how booking numbers look when nothing matches', async () => {
        vi.spyOn(adminApi, 'listBookings').mockResolvedValue(page([]));
        await open('/admin/bookings?q=nope');
        expect(
            await screen.findByText(/Booking numbers look like EF-7K2M-9Q4X/),
        ).toBeInTheDocument();
    });

    it('shows everything about one booking', async () => {
        vi.spyOn(adminApi, 'getBooking').mockResolvedValue(
            bookingDetail({ refunds: [adminRefund()] }),
        );
        await open(`/admin/bookings/${adminBooking().id}`);

        await screen.findByRole('heading', { level: 1, name: 'Booking EF-7K2M-9Q4X' });
        const attendees = screen.getByRole('table', { name: 'Attendees' });
        expect(within(attendees).getAllByRole('row')).toHaveLength(3);
        expect(within(attendees).getByText('TK-BBBB-2222')).toBeInTheDocument();
        expect(
            within(screen.getByRole('table', { name: 'Payments' })).getByRole('link', {
                name: 'PAY-4F7Q2M8K',
            }),
        ).toBeInTheDocument();
        expect(
            within(screen.getByRole('table', { name: 'Refunds' })).getByText(
                'Goodwill: the venue changed rooms.',
            ),
        ).toBeInTheDocument();
        expect(screen.getByText('Awaiting payment to confirmed')).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Asha Rai' })).toHaveAttribute(
            'href',
            `/admin/users/${adminBooking().userId}`,
        );
    });

    it('says when a booking does not exist', async () => {
        vi.spyOn(adminApi, 'getBooking').mockRejectedValue(
            new ApiError({ status: 404, code: 'NOT_FOUND', message: 'Booking not found.' }),
        );
        await open(`/admin/bookings/${adminBooking().id}`);
        expect(await screen.findByText('Could not load this booking.')).toBeInTheDocument();
    });
});

describe('payments and refunds', () => {
    it('refunds part of a payment, checking the amount first', async () => {
        vi.spyOn(adminApi, 'getPayment').mockResolvedValue(
            paymentDetail({
                payment: adminPayment({ status: 'PartiallyRefunded', refundedAmount: 200 }),
            }),
        );
        const refund = vi
            .spyOn(adminApi, 'refundPayment')
            .mockResolvedValue(adminRefund({ amount: 300 }));
        await open(`/admin/payments/${adminPayment().id}`);

        await userEvent.click(await screen.findByRole('button', { name: 'Refund' }));
        const dialog = screen.getByRole('dialog', { name: 'Refund booking EF-7K2M-9Q4X' });
        expect(
            within(dialog).getByRole('radio', { name: /Everything left: NPR\s?800/ }),
        ).toBeChecked();
        await userEvent.click(within(dialog).getByRole('radio', { name: 'Part of it' }));
        await userEvent.type(within(dialog).getByRole('textbox', { name: 'Amount' }), '900');
        await userEvent.type(
            within(dialog).getByRole('textbox', { name: 'Reason' }),
            'Seat was behind a pillar.',
        );
        await userEvent.click(within(dialog).getByRole('button', { name: 'Refund' }));
        expect(await within(dialog).findByText(/At most NPR\s?800/)).toBeInTheDocument();
        expect(refund).not.toHaveBeenCalled();

        await userEvent.clear(within(dialog).getByRole('textbox', { name: 'Amount' }));
        await userEvent.type(within(dialog).getByRole('textbox', { name: 'Amount' }), '300');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Refund' }));

        await waitFor(() =>
            expect(refund).toHaveBeenCalledWith(adminPayment().id, {
                amount: 300,
                reason: 'Seat was behind a pillar.',
            }),
        );
        expect(
            await screen.findByText(/Refund of NPR\s?300(\.00)? requested\./),
        ).toBeInTheDocument();
    });

    it('refunds everything left when no amount is given', async () => {
        vi.spyOn(adminApi, 'getPayment').mockResolvedValue(paymentDetail());
        const refund = vi
            .spyOn(adminApi, 'refundPayment')
            .mockResolvedValue(adminRefund({ amount: 1000 }));
        await open(`/admin/payments/${adminPayment().id}`);

        await userEvent.click(await screen.findByRole('button', { name: 'Refund' }));
        const dialog = screen.getByRole('dialog');
        await userEvent.type(
            within(dialog).getByRole('textbox', { name: 'Reason' }),
            'Event moved; attendee cannot come.',
        );
        await userEvent.click(within(dialog).getByRole('button', { name: 'Refund' }));
        await waitFor(() =>
            expect(refund).toHaveBeenCalledWith(adminPayment().id, {
                reason: 'Event moved; attendee cannot come.',
            }),
        );
    });

    it('explains why a payment cannot be refunded instead of offering it', async () => {
        vi.spyOn(adminApi, 'getPayment').mockResolvedValue(
            paymentDetail({ payment: adminPayment({ status: 'RefundPending' }) }),
        );
        await open(`/admin/payments/${adminPayment().id}`);
        expect(
            await screen.findByText('A refund is in progress; wait for it to finish.'),
        ).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Refund' })).not.toBeInTheDocument();
    });

    it('filters payments by provider', async () => {
        const list = vi.spyOn(adminApi, 'listPayments').mockResolvedValue(page([adminPayment()]));
        await open('/admin/payments?provider=esewa&status=Succeeded');
        await screen.findByRole('table', { name: 'Payments' });
        expect(list).toHaveBeenLastCalledWith({ status: 'Succeeded', provider: 'esewa' }, 1);
    });
});

describe('the audit log', () => {
    it('shows who changed what, and narrows to one record on request', async () => {
        const list = vi.spyOn(adminApi, 'listAudit').mockResolvedValue(page([auditEntry()]));
        vi.spyOn(adminApi, 'auditActions').mockResolvedValue(['event.moderated', 'user.suspended']);
        await open('/admin/audit-log');

        const table = await screen.findByRole('table', { name: 'Audit log' });
        const [, row] = within(table).getAllByRole('row');
        if (!row) throw new Error('No entry row.');
        expect(row).toHaveTextContent('Event moderated');
        expect(row).toHaveTextContent('moderationNone → Hidden');
        expect(row).toHaveTextContent('reason— → Reported as spam twice.');
        expect(within(row).getByRole('link', { name: 'Mira Admin' })).toHaveAttribute(
            'href',
            `/admin/users/${adminUser.id}`,
        );

        await userEvent.click(within(row).getByRole('button', { name: 'Its history' }));
        await waitFor(() =>
            expect(list).toHaveBeenLastCalledWith({ entityId: adminEvent().id }, 1),
        );
        expect(screen.getByText('Changes to one record')).toBeInTheDocument();
    });

    it('filters by action, and by whole days', async () => {
        const list = vi.spyOn(adminApi, 'listAudit').mockResolvedValue(page([]));
        vi.spyOn(adminApi, 'auditActions').mockResolvedValue(['event.moderated', 'user.suspended']);
        await open('/admin/audit-log');
        await screen.findByText('Nothing recorded yet.');

        await userEvent.click(screen.getByRole('combobox', { name: 'What happened' }));
        await userEvent.click(await screen.findByRole('option', { name: 'Account suspended' }));
        await waitFor(() => expect(list).toHaveBeenLastCalledWith({ action: 'user.suspended' }, 1));

        await userEvent.type(screen.getByLabelText('From'), '2027-03-02');
        await userEvent.type(screen.getByLabelText('To'), '2027-03-01');
        await userEvent.click(screen.getByRole('button', { name: 'Apply dates' }));
        expect(screen.getByText('The end is before the start')).toBeInTheDocument();
        expect(list).toHaveBeenLastCalledWith({ action: 'user.suspended' }, 1);
        expect(screen.getByText('Nothing recorded matches these filters.')).toBeInTheDocument();
    });
});

describe('settings', () => {
    it('pauses a provider and lengthens holds, with a reason', async () => {
        vi.spyOn(adminApi, 'getSettings').mockResolvedValue(settings());
        const update = vi.spyOn(adminApi, 'updateSettings').mockResolvedValue(
            settings({
                reservationMinutes: { value: 30, configured: 15, override: 30, min: 1, max: 120 },
                providers: [
                    { code: 'esewa', name: 'eSewa', isSimulated: false, paused: true },
                    {
                        code: 'simulated',
                        name: 'Simulated payment (test money)',
                        isSimulated: true,
                        paused: false,
                    },
                ],
                updatedAtUtc: '2026-12-02T08:00:00Z',
                updatedByName: 'Asha Rai',
            }),
        );
        await open('/admin/settings');

        const save = await screen.findByRole('button', { name: 'Save settings' });
        expect(save).toBeDisabled();
        expect(screen.getByText('In force: 15 minutes, as configured.')).toBeInTheDocument();
        expect(screen.getByText('2.5% of each paid booking')).toBeInTheDocument();
        await userEvent.type(
            screen.getByRole('textbox', { name: 'Hold unpaid places for (minutes)' }),
            '30',
        );
        await userEvent.click(screen.getByRole('switch', { name: 'eSewa: taking payments' }));
        expect(screen.getByRole('switch', { name: 'eSewa: paused' })).not.toBeChecked();
        await userEvent.click(save);
        expect(await screen.findByText(/At least 10 characters/)).toBeInTheDocument();

        await userEvent.type(
            screen.getByRole('textbox', { name: 'Reason' }),
            'eSewa outage; longer holds meanwhile.',
        );
        await userEvent.click(save);

        await waitFor(() =>
            expect(update).toHaveBeenCalledWith({
                reservationMinutes: 30,
                maxPlacesPerUserPerEvent: null,
                pausedProviders: ['esewa'],
                reason: 'eSewa outage; longer holds meanwhile.',
            }),
        );
        expect(await screen.findByText(/Settings saved/)).toBeInTheDocument();
        expect(await screen.findByText(/Last changed .* by Asha Rai\./)).toBeInTheDocument();
        expect(screen.getByRole('textbox', { name: 'Reason' })).toHaveValue('');
    });

    it('checks the range before sending', async () => {
        vi.spyOn(adminApi, 'getSettings').mockResolvedValue(settings());
        const update = vi.spyOn(adminApi, 'updateSettings');
        await open('/admin/settings');

        await userEvent.type(
            await screen.findByRole('textbox', {
                name: 'Most places one person can hold at an event',
            }),
            '5000',
        );
        await userEvent.type(
            screen.getByRole('textbox', { name: 'Reason' }),
            'Corporate block bookings this week.',
        );
        await userEvent.click(screen.getByRole('button', { name: 'Save settings' }));

        expect(
            await screen.findByText(
                /A whole number from 1 to 1000, or empty for the configured 100/,
            ),
        ).toBeInTheDocument();
        expect(update).not.toHaveBeenCalled();
    });

    it('warns when every provider is paused', async () => {
        vi.spyOn(adminApi, 'getSettings').mockResolvedValue(
            settings({
                providers: [{ code: 'esewa', name: 'eSewa', isSimulated: false, paused: true }],
            }),
        );
        await open('/admin/settings');
        expect(
            await screen.findByText(/nobody can pay for a booking right now/),
        ).toBeInTheDocument();
    });
});
