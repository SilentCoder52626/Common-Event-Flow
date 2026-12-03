import { createFileRoute } from '@tanstack/react-router';
import { AuditLogPage } from '~features/admin/components/AuditLogPage';
import type { AuditFilters } from '~features/admin/helpers/audit';
import { compact, dayParam, guidParam, pageParam, textParam } from '~features/admin/helpers/search';

interface AuditSearch {
    action?: string;
    type?: string;
    entity?: string;
    actor?: string;
    from?: string;
    to?: string;
    page?: number;
}

const actionPattern = /^[a-z_]+\.[a-z_]+$/;
const typePattern = /^[A-Za-z]+$/;

export const Route = createFileRoute('/_authenticated/admin/audit-log')({
    validateSearch: (search: Record<string, unknown>): AuditSearch => {
        const action = textParam(search.action, 100);
        const type = textParam(search.type, 60);
        const from = dayParam(search.from);
        const to = dayParam(search.to);
        return compact({
            action: action && actionPattern.test(action) ? action : undefined,
            type: type && typePattern.test(type) ? type : undefined,
            entity: guidParam(search.entity),
            actor: guidParam(search.actor),
            from,
            // A range that ends before it starts is dropped rather than sent.
            to: to && !(from && to < from) ? to : undefined,
            page: pageParam(search.page),
        });
    },
    component: function AuditLogRoute() {
        const { action, type, entity, actor, from, to, page = 1 } = Route.useSearch();
        const navigate = Route.useNavigate();
        const filters: AuditFilters = compact({
            action,
            entityType: type,
            entityId: entity,
            actorUserId: actor,
            from,
            to,
        });
        return (
            <AuditLogPage
                filters={filters}
                page={page}
                onNavigate={(next, nextPage) =>
                    void navigate({
                        search: compact({
                            action: next.action,
                            type: next.entityType,
                            entity: next.entityId,
                            actor: next.actorUserId,
                            from: next.from,
                            to: next.to,
                            page: nextPage > 1 ? nextPage : undefined,
                        }),
                        replace: true,
                    })
                }
            />
        );
    },
});
