import { createFileRoute } from '@tanstack/react-router';
import { BookingPage } from '~features/bookings/components/BookingPage';

export const Route = createFileRoute('/_authenticated/bookings/$bookingId')({
    component: function BookingRoute() {
        const { bookingId } = Route.useParams();
        return <BookingPage key={bookingId} bookingId={bookingId} />;
    },
});
