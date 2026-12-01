import { createFileRoute } from '@tanstack/react-router';
import { MyTicketsPage } from '~features/tickets/components/MyTicketsPage';

interface MyTicketsSearch {
    page?: number;
}

export const Route = createFileRoute('/_authenticated/tickets/')({
    validateSearch: (search: Record<string, unknown>): MyTicketsSearch => {
        const page = Number(search.page);
        return Number.isInteger(page) && page > 1 ? { page } : {};
    },
    component: function MyTicketsRoute() {
        const { page = 1 } = Route.useSearch();
        return <MyTicketsPage page={page} />;
    },
});
