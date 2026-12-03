import { createFileRoute } from '@tanstack/react-router';
import { BookingDetailPage } from '~features/admin/components/BookingDetailPage';

export const Route = createFileRoute('/_authenticated/admin/bookings/$bookingId')({
    component: function AdminBookingRoute() {
        const { bookingId } = Route.useParams();
        return <BookingDetailPage key={bookingId} bookingId={bookingId} />;
    },
});
