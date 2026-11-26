import { createFileRoute } from '@tanstack/react-router';
import { MyEventsPage } from '~features/organizer/components/MyEventsPage';

interface MyEventsSearch {
    page?: number;
}

export const Route = createFileRoute('/_authenticated/organizer/events/')({
    validateSearch: (search: Record<string, unknown>): MyEventsSearch => {
        const page = Number(search.page);
        return Number.isInteger(page) && page > 1 ? { page } : {};
    },
    component: function MyEventsRoute() {
        const { page = 1 } = Route.useSearch();
        return <MyEventsPage page={page} />;
    },
});
