import { createFileRoute } from '@tanstack/react-router';
import { CheckInPage } from '~features/checkin/components/CheckInPage';

export const Route = createFileRoute('/_authenticated/organizer/events/$eventId_/check-in')({
    component: function CheckInRoute() {
        const { eventId } = Route.useParams();
        return <CheckInPage key={eventId} eventId={eventId} />;
    },
});
