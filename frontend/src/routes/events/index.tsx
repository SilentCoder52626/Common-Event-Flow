import { createFileRoute } from '@tanstack/react-router';
import { SearchPage } from '~features/events/components/SearchPage';
import { parseDiscoverSearch } from '~features/events/helpers/discoverSearch';

export const Route = createFileRoute('/events/')({
    validateSearch: parseDiscoverSearch,
    component: function EventsRoute() {
        return <SearchPage search={Route.useSearch()} />;
    },
});
