import { createFileRoute } from '@tanstack/react-router';
import { EventWorkspacePage } from '~features/organizer/components/EventWorkspacePage';
import { workspaceTabs, type WorkspaceTab } from '~features/organizer/helpers/workspaceTabs';

interface WorkspaceSearch {
    tab?: Exclude<WorkspaceTab, 'details'>;
}

export const Route = createFileRoute('/_authenticated/organizer/events/$eventId')({
    validateSearch: (search: Record<string, unknown>): WorkspaceSearch =>
        workspaceTabs.includes(search.tab as WorkspaceTab) && search.tab !== 'details'
            ? { tab: search.tab as WorkspaceSearch['tab'] }
            : {},
    component: function EventRoute() {
        const { eventId } = Route.useParams();
        const { tab = 'details' } = Route.useSearch();
        return <EventWorkspacePage eventId={eventId} tab={tab} />;
    },
});
