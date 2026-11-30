import { createFileRoute } from '@tanstack/react-router';
import { MyBookingsPage } from '~features/bookings/components/MyBookingsPage';

interface MyBookingsSearch {
    page?: number;
}

export const Route = createFileRoute('/_authenticated/bookings/')({
    validateSearch: (search: Record<string, unknown>): MyBookingsSearch => {
        const page = Number(search.page);
        return Number.isInteger(page) && page > 1 ? { page } : {};
    },
    component: function MyBookingsRoute() {
        const { page = 1 } = Route.useSearch();
        return <MyBookingsPage page={page} />;
    },
});
