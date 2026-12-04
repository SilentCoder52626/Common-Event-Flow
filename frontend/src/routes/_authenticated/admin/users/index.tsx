import { createFileRoute } from '@tanstack/react-router';
import { UsersPage } from '~features/admin/components/UsersPage';
import { platformRoles, userStatuses } from '~features/admin/helpers/labels';
import { compact, oneOf, pageParam, textParam } from '~features/admin/helpers/search';
import type { PlatformRole, UserStatus } from '~features/admin/types';

interface UsersSearch {
    q?: string;
    status?: UserStatus;
    role?: PlatformRole;
    page?: number;
}

export const Route = createFileRoute('/_authenticated/admin/users/')({
    validateSearch: (search: Record<string, unknown>): UsersSearch =>
        compact({
            q: textParam(search.q),
            status: oneOf(search.status, userStatuses),
            role: oneOf(search.role, platformRoles),
            page: pageParam(search.page),
        }),
    component: function UsersRoute() {
        const { q, status, role, page = 1 } = Route.useSearch();
        const navigate = Route.useNavigate();
        return (
            <UsersPage
                query={compact({ search: q, status, role })}
                page={page}
                onNavigate={(query, next) =>
                    void navigate({
                        search: compact({
                            q: query.search,
                            status: query.status,
                            page: next > 1 ? next : undefined,
                        }),
                        replace: true,
                    })
                }
            />
        );
    },
});
