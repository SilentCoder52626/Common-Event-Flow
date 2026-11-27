import { createFileRoute } from '@tanstack/react-router';
import { OrganizerPage } from '~features/events/components/OrganizerPage';

interface OrganizerSearch {
    period?: 'past';
    page?: number;
}

export const Route = createFileRoute('/organizers/$organizerId')({
    validateSearch: (search: Record<string, unknown>): OrganizerSearch => {
        const page = Number(search.page);
        return {
            ...(search.period === 'past' ? { period: 'past' as const } : {}),
            ...(Number.isInteger(page) && page > 1 ? { page } : {}),
        };
    },
    component: function OrganizerRoute() {
        const { organizerId } = Route.useParams();
        const { period = 'upcoming', page = 1 } = Route.useSearch();
        return (
            <OrganizerPage
                key={organizerId}
                organizerId={organizerId}
                period={period}
                page={page}
            />
        );
    },
});
