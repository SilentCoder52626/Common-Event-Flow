import { createFileRoute } from '@tanstack/react-router';
import { TicketPage } from '~features/tickets/components/TicketPage';

export const Route = createFileRoute('/_authenticated/tickets/$code')({
    component: function TicketRoute() {
        const { code } = Route.useParams();
        return <TicketPage key={code} code={code} />;
    },
});
