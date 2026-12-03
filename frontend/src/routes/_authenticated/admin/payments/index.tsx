import { createFileRoute } from '@tanstack/react-router';
import { PaymentsPage } from '~features/admin/components/PaymentsPage';
import { knownProviders } from '~features/admin/helpers/payments';
import { paymentStatuses } from '~features/admin/helpers/labels';
import { compact, oneOf, pageParam, textParam } from '~features/admin/helpers/search';
import type { PaymentStatus } from '~features/payments/types';

interface PaymentsSearch {
    q?: string;
    status?: PaymentStatus;
    provider?: string;
    page?: number;
}

const providerCodes = knownProviders.map((p) => p.code as string);

export const Route = createFileRoute('/_authenticated/admin/payments/')({
    validateSearch: (search: Record<string, unknown>): PaymentsSearch =>
        compact({
            q: textParam(search.q),
            status: oneOf(search.status, paymentStatuses),
            provider: oneOf(search.provider, providerCodes),
            page: pageParam(search.page),
        }),
    component: function PaymentsRoute() {
        const { q, status, provider, page = 1 } = Route.useSearch();
        const navigate = Route.useNavigate();
        return (
            <PaymentsPage
                query={compact({ search: q, status, provider })}
                page={page}
                onNavigate={(query, next) =>
                    void navigate({
                        search: compact({
                            q: query.search,
                            status: query.status,
                            provider: query.provider,
                            page: next > 1 ? next : undefined,
                        }),
                        replace: true,
                    })
                }
            />
        );
    },
});
