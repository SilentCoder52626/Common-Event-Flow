import { createFileRoute } from '@tanstack/react-router';
import { EventReportPage, type ReportView } from '~features/reports/components/EventReportPage';
import type { BookingStatus } from '~features/bookings/types';
import type { PaymentStatus } from '~features/payments/types';
import { bookingStatuses, isIsoDay, paymentStatuses } from '~features/reports/helpers/filters';
import type { AttendeeQuery, AttendeeScope, ReportFilter } from '~features/reports/types';

interface ReportSearch {
    view?: 'attendees';
    q?: string;
    scope?: AttendeeScope;
    in?: 'yes' | 'no';
    page?: number;
    // The overview's filters (FR-DASH-07).
    from?: string;
    to?: string;
    ticket?: string;
    session?: string;
    booking?: BookingStatus;
    payment?: PaymentStatus;
}

const id = /^[\w-]{1,64}$/;
const idOf = (value: unknown): string | undefined =>
    typeof value === 'string' && id.test(value) ? value : undefined;

/** The overview's filters from the address, dropping anything malformed or a start after the end. */
const filterFrom = (search: Record<string, unknown>): ReportFilter => {
    const from = isIsoDay(search.from) ? search.from : undefined;
    const to = isIsoDay(search.to) && !(from && search.to < from) ? search.to : undefined;
    return {
        ...(from ? { from } : {}),
        ...(to ? { to } : {}),
        ...(idOf(search.ticket) ? { ticketTypeId: idOf(search.ticket) } : {}),
        ...(idOf(search.session) ? { slotId: idOf(search.session) } : {}),
        ...(bookingStatuses.includes(search.booking as BookingStatus)
            ? { bookingStatus: search.booking as BookingStatus }
            : {}),
        ...(paymentStatuses.includes(search.payment as PaymentStatus)
            ? { paymentStatus: search.payment as PaymentStatus }
            : {}),
    };
};

const filterSearch = (filter: ReportFilter): Partial<ReportSearch> => ({
    ...(filter.from ? { from: filter.from } : {}),
    ...(filter.to ? { to: filter.to } : {}),
    ...(filter.ticketTypeId ? { ticket: filter.ticketTypeId } : {}),
    ...(filter.slotId ? { session: filter.slotId } : {}),
    ...(filter.bookingStatus ? { booking: filter.bookingStatus } : {}),
    ...(filter.paymentStatus ? { payment: filter.paymentStatus } : {}),
});

const scopes: AttendeeScope[] = ['Confirmed', 'Active', 'Cancelled', 'All'];

export const Route = createFileRoute('/_authenticated/organizer/events/$eventId_/report')({
    // The view and every filter live in the URL, so a filtered report can be bookmarked or shared.
    validateSearch: (search: Record<string, unknown>): ReportSearch => {
        const page = Number(search.page);
        const q = typeof search.q === 'string' ? search.q.trim().slice(0, 100) : '';
        if (search.view !== 'attendees') return filterSearch(filterFrom(search));
        return {
            ...(search.view === 'attendees' ? { view: 'attendees' as const } : {}),
            ...(q ? { q } : {}),
            ...(scopes.includes(search.scope as AttendeeScope) && search.scope !== 'Confirmed'
                ? { scope: search.scope as AttendeeScope }
                : {}),
            ...(search.in === 'yes' || search.in === 'no' ? { in: search.in } : {}),
            ...(Number.isInteger(page) && page > 1 ? { page } : {}),
        };
    },
    component: function ReportRoute() {
        const { eventId } = Route.useParams();
        const search = Route.useSearch();
        const navigate = Route.useNavigate();
        const query: AttendeeQuery = {
            ...(search.q ? { search: search.q } : {}),
            ...(search.scope ? { scope: search.scope } : {}),
            ...(search.in ? { checkedIn: search.in === 'yes' } : {}),
        };
        const filter: ReportFilter = filterFrom(search);
        const go = (view: ReportView, next: AttendeeQuery, page: number): void =>
            void navigate({
                search: {
                    ...(view === 'attendees' ? { view: 'attendees' as const } : {}),
                    ...(next.search ? { q: next.search } : {}),
                    ...(next.scope && next.scope !== 'Confirmed' ? { scope: next.scope } : {}),
                    ...(next.checkedIn === undefined
                        ? {}
                        : { in: next.checkedIn ? ('yes' as const) : ('no' as const) }),
                    ...(page > 1 ? { page } : {}),
                },
                replace: true,
            });
        return (
            <EventReportPage
                key={eventId}
                eventId={eventId}
                view={search.view ?? 'overview'}
                query={query}
                page={search.page ?? 1}
                filter={filter}
                onNavigate={go}
                onFilterChange={(next) =>
                    void navigate({ search: filterSearch(next), replace: true })
                }
            />
        );
    },
});
