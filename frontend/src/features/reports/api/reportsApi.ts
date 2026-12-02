import { apiClient } from '@/lib/apiClient';
import type { AttendeeList, AttendeeQuery, EventSales, EventSummary, ReportFilter } from '../types';

const base = (eventId: string): string =>
    `/organizer/events/${encodeURIComponent(eventId)}/reports`;

const params = (query: AttendeeQuery): Record<string, string | boolean> => ({
    ...(query.search ? { search: query.search } : {}),
    ...(query.scope ? { scope: query.scope } : {}),
    ...(query.checkedIn === undefined ? {} : { checkedIn: query.checkedIn }),
});

/** Only the filters that are set, under the server's names. */
const filterParams = (filter: ReportFilter): Record<string, string> =>
    Object.fromEntries(
        Object.entries(filter).filter((entry): entry is [string, string] => Boolean(entry[1])),
    );

/** "attendees-….csv" from Content-Disposition (RFC 6266 filename*, then filename). */
export const fileNameFrom = (disposition: string | undefined, fallback: string): string => {
    if (!disposition) return fallback;
    const star = /filename\*=UTF-8''([^;]+)/i.exec(disposition);
    if (star?.[1]) return decodeURIComponent(star[1]);
    const plain = /filename="?([^";]+)"?/i.exec(disposition);
    return plain?.[1] ?? fallback;
};

export const reportsApi = {
    async summary(eventId: string, filter: ReportFilter = {}): Promise<EventSummary> {
        const { data } = await apiClient.get<EventSummary>(`${base(eventId)}/summary`, {
            params: filterParams(filter),
        });
        return data;
    },

    async sales(eventId: string, filter: ReportFilter = {}): Promise<EventSales> {
        const { data } = await apiClient.get<EventSales>(`${base(eventId)}/sales`, {
            params: filterParams(filter),
        });
        return data;
    },

    async attendees(
        eventId: string,
        query: AttendeeQuery,
        page: number,
        pageSize = 50,
    ): Promise<AttendeeList> {
        const { data } = await apiClient.get<AttendeeList>(`${base(eventId)}/attendees`, {
            params: { page, pageSize, ...params(query) },
        });
        return data;
    },

    /** The attendee CSV as a file to save; the export is audited on the server. */
    async exportAttendees(
        eventId: string,
        query: AttendeeQuery,
    ): Promise<{ blob: Blob; fileName: string }> {
        const response = await apiClient.get<Blob>(`${base(eventId)}/attendees/export`, {
            params: params(query),
            responseType: 'blob',
        });
        return {
            blob: response.data,
            fileName: fileNameFrom(
                response.headers['content-disposition'] as string | undefined,
                'attendees.csv',
            ),
        };
    },
};

export const reportKeys = {
    all: (eventId: string) => ['reports', eventId] as const,
    summary: (eventId: string, filter: ReportFilter = {}) =>
        ['reports', eventId, 'summary', filter] as const,
    sales: (eventId: string, filter: ReportFilter = {}) =>
        ['reports', eventId, 'sales', filter] as const,
    attendees: (eventId: string, query: AttendeeQuery, page: number) =>
        ['reports', eventId, 'attendees', query, page] as const,
};
