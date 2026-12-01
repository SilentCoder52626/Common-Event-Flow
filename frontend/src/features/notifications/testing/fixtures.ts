import type { Inbox, InboxItem } from '../types';

export const inboxItem = (overrides: Partial<InboxItem> = {}): InboxItem => ({
    id: 'n-1',
    type: 'booking.confirmed',
    title: 'Booking confirmed: Kathmandu Design Sprint',
    body: 'You are booked for Kathmandu Design Sprint.',
    link: '/bookings/booking-1',
    createdAtUtc: new Date(Date.now() - 5 * 60_000).toISOString(),
    readAtUtc: null,
    ...overrides,
});

export const inbox = (
    items: InboxItem[],
    unreadCount = items.filter((i) => i.readAtUtc === null).length,
): Inbox => ({
    page: {
        items,
        page: 1,
        pageSize: 20,
        totalCount: items.length,
        totalPages: items.length === 0 ? 0 : 1,
        hasNextPage: false,
    },
    unreadCount,
});
