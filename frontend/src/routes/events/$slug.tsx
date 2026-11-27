import { createFileRoute } from '@tanstack/react-router';
import { EventPage } from '~features/events/components/EventPage';

export const Route = createFileRoute('/events/$slug')({
    component: function EventRoute() {
        const { slug } = Route.useParams();
        return <EventPage key={slug} slug={slug} />;
    },
});
