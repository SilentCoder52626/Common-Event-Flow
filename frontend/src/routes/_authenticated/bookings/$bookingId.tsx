import { createFileRoute } from '@tanstack/react-router';
import { BookingPage } from '~features/bookings/components/BookingPage';
import { parsePaymentReturn } from '~features/payments/helpers/payments';

export const Route = createFileRoute('/_authenticated/bookings/$bookingId')({
    // ?payment=…[&cancelled=1]: the payer is back from a payment provider.
    validateSearch: parsePaymentReturn,
    component: function BookingRoute() {
        const { bookingId } = Route.useParams();
        const search = Route.useSearch();
        const navigate = Route.useNavigate();
        return (
            <BookingPage
                key={bookingId}
                bookingId={bookingId}
                paymentReturn={search}
                onDismissPaymentReturn={() => void navigate({ search: {}, replace: true })}
            />
        );
    },
});
