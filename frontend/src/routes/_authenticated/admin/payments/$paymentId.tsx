import { createFileRoute } from '@tanstack/react-router';
import { PaymentDetailPage } from '~features/admin/components/PaymentDetailPage';

export const Route = createFileRoute('/_authenticated/admin/payments/$paymentId')({
    component: function AdminPaymentRoute() {
        const { paymentId } = Route.useParams();
        return <PaymentDetailPage key={paymentId} paymentId={paymentId} />;
    },
});
