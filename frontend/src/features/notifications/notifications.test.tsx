import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { bookingsApi } from '~features/bookings/api/bookingsApi';
import { bookingDetail } from '~features/bookings/testing/fixtures';
import { notificationsApi } from './api/notificationsApi';
import { relativeTime } from './helpers/relativeTime';
import { inbox, inboxItem } from './testing/fixtures';

afterEach(() => {
    tokenStore.clear();
});

const items = () => [
    inboxItem(),
    inboxItem({
        id: 'n-2',
        type: 'event.changed',
        title: 'Change to Kathmandu Design Sprint',
        body: 'The time of Kathmandu Design Sprint has changed.',
        link: '/bookings',
        createdAtUtc: new Date(Date.now() - 26 * 3600_000).toISOString(),
        readAtUtc: new Date().toISOString(),
    }),
];

describe('the bell', () => {
    it('shows how many are unread and is not there for visitors', async () => {
        vi.spyOn(notificationsApi, 'unreadCount').mockResolvedValue(3);
        await renderApp('/', { signedIn: true });

        expect(
            await screen.findByRole('button', { name: 'Notifications, 3 unread' }),
        ).toBeInTheDocument();
    });

    it('is not shown to visitors', async () => {
        const count = vi.spyOn(notificationsApi, 'unreadCount');
        await renderApp('/');

        expect(screen.queryByRole('button', { name: /^Notifications/ })).not.toBeInTheDocument();
        expect(count).not.toHaveBeenCalled();
    });

    it('lists the latest, and opening one marks it read and goes where it points', async () => {
        vi.spyOn(notificationsApi, 'unreadCount').mockResolvedValue(1);
        const list = vi.spyOn(notificationsApi, 'list').mockResolvedValue(inbox(items()));
        const markRead = vi
            .spyOn(notificationsApi, 'markRead')
            .mockResolvedValue(inboxItem({ readAtUtc: new Date().toISOString() }));
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(bookingDetail());
        const { router } = await renderApp('/', { signedIn: true });

        await userEvent.click(
            await screen.findByRole('button', { name: 'Notifications, 1 unread' }),
        );
        const panel = await screen.findByRole('dialog', { name: 'Notifications' });
        expect(list).toHaveBeenCalledWith(1, false, 8);
        const [first, second] = await within(panel).findAllByRole('listitem');
        if (!first || !second) throw new Error('two notifications expected');
        const entries = [first, second];
        expect(entries[0]).toHaveTextContent('Unread: Booking confirmed: Kathmandu Design Sprint');
        expect(entries[0]).toHaveTextContent('5 minutes ago');
        expect(entries[1]).not.toHaveTextContent('Unread');
        expect(entries[1]).toHaveTextContent('yesterday');

        await userEvent.click(within(first).getByRole('button'));

        expect(markRead).toHaveBeenCalledWith('n-1');
        await waitFor(() => expect(router.state.location.pathname).toBe('/bookings/booking-1'));
        expect(screen.queryByRole('dialog', { name: 'Notifications' })).not.toBeInTheDocument();
    });

    it('marks everything read, and says when there is nothing', async () => {
        vi.spyOn(notificationsApi, 'unreadCount').mockResolvedValueOnce(2).mockResolvedValue(0);
        vi.spyOn(notificationsApi, 'list')
            .mockResolvedValueOnce(inbox(items(), 2))
            .mockResolvedValue(inbox([]));
        const markAll = vi.spyOn(notificationsApi, 'markAllRead').mockResolvedValue(2);
        await renderApp('/', { signedIn: true });

        await userEvent.click(
            await screen.findByRole('button', { name: 'Notifications, 2 unread' }),
        );
        await userEvent.click(await screen.findByRole('button', { name: 'Mark all as read' }));

        expect(markAll).toHaveBeenCalledOnce();
        expect(await screen.findByText(/You are all caught up/)).toBeInTheDocument();
        // The clicked button is gone; focus moved to the panel's heading rather than being lost.
        expect(document.activeElement).toHaveTextContent('Notifications');
        expect(document.querySelector('[role=dialog]')).toContainElement(
            document.activeElement as HTMLElement,
        );
        await userEvent.keyboard('{Escape}');
        const bell = await screen.findByRole('button', { name: 'Notifications' });
        await waitFor(() => expect(bell).toHaveFocus());
    });
});

describe('the notifications page', () => {
    it('shows everything or only what is unread', async () => {
        vi.spyOn(notificationsApi, 'unreadCount').mockResolvedValue(1);
        const list = vi
            .spyOn(notificationsApi, 'list')
            .mockImplementation((_, unreadOnly) =>
                Promise.resolve(unreadOnly ? inbox([inboxItem()], 1) : inbox(items(), 1)),
            );
        const { router } = await renderApp('/notifications', { signedIn: true });

        const main = await screen.findByRole('main');
        expect(await within(main).findByText('1 unread')).toBeInTheDocument();
        expect(within(main).getAllByRole('listitem')).toHaveLength(2);

        await userEvent.click(within(main).getByRole('tab', { name: 'Unread' }));

        await waitFor(() => expect(router.state.location.search).toEqual({ unread: true }));
        await waitFor(() => expect(within(main).getAllByRole('listitem')).toHaveLength(1));
        expect(list).toHaveBeenLastCalledWith(1, true, 20);
    });

    it('explains an empty inbox', async () => {
        vi.spyOn(notificationsApi, 'unreadCount').mockResolvedValue(0);
        vi.spyOn(notificationsApi, 'list').mockResolvedValue(inbox([]));
        await renderApp('/notifications', { signedIn: true });

        expect(await screen.findByText('No notifications yet')).toBeInTheDocument();
        expect(screen.getByText('Nothing unread.')).toBeInTheDocument();
    });
});

describe('relative times', () => {
    it.each([
        [10_000, 'just now'],
        [5 * 60_000, '5 minutes ago'],
        [3 * 3600_000, '3 hours ago'],
        [26 * 3600_000, 'yesterday'],
        [15 * 24 * 3600_000, '2 weeks ago'],
    ])('%i ms ago reads "%s"', (ago, expected) => {
        const now = Date.parse('2027-03-20T12:00:00Z');
        expect(relativeTime(new Date(now - ago).toISOString(), now)).toBe(expected);
    });
});
