import { createFileRoute } from '@tanstack/react-router';
import { NotificationsPage } from '~features/notifications/components/NotificationsPage';

interface NotificationsSearch {
    page?: number;
    unread?: true;
}

export const Route = createFileRoute('/_authenticated/notifications')({
    validateSearch: (search: Record<string, unknown>): NotificationsSearch => {
        const page = Number(search.page);
        return {
            ...(Number.isInteger(page) && page > 1 ? { page } : {}),
            ...(search.unread === true || search.unread === 'true' || search.unread === 1
                ? { unread: true as const }
                : {}),
        };
    },
    component: function NotificationsRoute() {
        const { page = 1, unread } = Route.useSearch();
        return <NotificationsPage page={page} unreadOnly={unread === true} />;
    },
});
