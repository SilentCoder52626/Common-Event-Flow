import type { Page } from '~features/organizer/types';

/** An entry in my in-app inbox. */
export interface InboxItem {
    id: string;
    type: string;
    title: string;
    body: string;
    /** A path within the app ("/bookings/…"), or null. */
    link: string | null;
    createdAtUtc: string;
    readAtUtc: string | null;
}

/** GET /notifications. */
export interface Inbox {
    page: Page<InboxItem>;
    unreadCount: number;
}
