import { createFileRoute } from '@tanstack/react-router';
import { EventsPage } from '~features/admin/components/EventsPage';
import { eventStatuses, moderations } from '~features/admin/helpers/labels';
import { compact, oneOf, pageParam, textParam } from '~features/admin/helpers/search';
import type { EventModeration, EventStatus } from '~features/organizer/types';

interface EventsSearch {
    q?: string;
    status?: EventStatus;
    moderation?: EventModeration;
    page?: number;
}

export const Route = createFileRoute('/_authenticated/admin/events')({
    validateSearch: (search: Record<string, unknown>): EventsSearch =>
        compact({
            q: textParam(search.q),
            status: oneOf(search.status, eventStatuses),
            moderation: oneOf(search.moderation, moderations),
            page: pageParam(search.page),
        }),
    component: function EventsRoute() {
        const { q, status, moderation, page = 1 } = Route.useSearch();
        const navigate = Route.useNavigate();
        return (
            <EventsPage
                query={compact({ search: q, status, moderation })}
                page={page}
                onNavigate={(query, next) =>
                    void navigate({
                        search: compact({
                            q: query.search,
                            status: query.status,
                            moderation: query.moderation,
                            page: next > 1 ? next : undefined,
                        }),
                        replace: true,
                    })
                }
            />
        );
    },
});
