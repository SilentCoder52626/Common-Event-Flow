import { createFileRoute } from '@tanstack/react-router';
import { BookingsPage } from '~features/admin/components/BookingsPage';
import { bookingStatuses } from '~features/admin/helpers/labels';
import { compact, guidParam, oneOf, pageParam, textParam } from '~features/admin/helpers/search';
import type { BookingStatus } from '~features/bookings/types';

interface BookingsSearch {
    q?: string;
    status?: BookingStatus;
    event?: string;
    page?: number;
}

export const Route = createFileRoute('/_authenticated/admin/bookings/')({
    validateSearch: (search: Record<string, unknown>): BookingsSearch =>
        compact({
            q: textParam(search.q),
            status: oneOf(search.status, bookingStatuses),
            event: guidParam(search.event),
            page: pageParam(search.page),
        }),
    component: function BookingsRoute() {
        const { q, status, event, page = 1 } = Route.useSearch();
        const navigate = Route.useNavigate();
        return (
            <BookingsPage
                query={compact({ search: q, status, eventId: event })}
                page={page}
                onNavigate={(query, next) =>
                    void navigate({
                        search: compact({
                            q: query.search,
                            status: query.status,
                            event: query.eventId,
                            page: next > 1 ? next : undefined,
                        }),
                        replace: true,
                    })
                }
            />
        );
    },
});
