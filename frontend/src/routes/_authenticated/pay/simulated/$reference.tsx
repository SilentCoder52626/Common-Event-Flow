import { createFileRoute } from '@tanstack/react-router';
import { SimulatedGatewayPage } from '~features/payments/components/SimulatedGatewayPage';

export const Route = createFileRoute('/_authenticated/pay/simulated/$reference')({
    component: function SimulatedGatewayRoute() {
        const { reference } = Route.useParams();
        return <SimulatedGatewayPage reference={reference} />;
    },
});
