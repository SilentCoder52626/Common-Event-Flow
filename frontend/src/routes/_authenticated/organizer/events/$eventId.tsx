import { createFileRoute } from '@tanstack/react-router';
import { EventOverviewPage } from '~features/organizer/components/EventOverviewPage';

export const Route = createFileRoute('/_authenticated/organizer/events/$eventId')({
    component: function EventRoute() {
        const { eventId } = Route.useParams();
        return <EventOverviewPage eventId={eventId} />;
    },
});
