import { apiClient } from '@/lib/apiClient';
import type { TicketRequest, TicketType } from '../types';

const ticketsPath = (eventId: string): string =>
    `/organizer/events/${encodeURIComponent(eventId)}/tickets`;
const ticketPath = (eventId: string, ticketId: string): string =>
    `${ticketsPath(eventId)}/${encodeURIComponent(ticketId)}`;

export const ticketsApi = {
    async list(eventId: string): Promise<TicketType[]> {
        const { data } = await apiClient.get<TicketType[]>(ticketsPath(eventId));
        return data;
    },

    async create(eventId: string, body: TicketRequest): Promise<TicketType> {
        const { data } = await apiClient.post<TicketType>(ticketsPath(eventId), body);
        return data;
    },

    /**
     * 409 STALE_VERSION if the ticket changed since `version` was read; 409 CAPACITY_BELOW_BOOKED
     * if the quantity is cut below the places already booked or held.
     */
    async update(
        eventId: string,
        ticketId: string,
        body: TicketRequest,
        version: string,
    ): Promise<TicketType> {
        const { data } = await apiClient.put<TicketType>(ticketPath(eventId, ticketId), {
            ...body,
            version,
        });
        return data;
    },

    /** Only before the event's first publication; afterwards 409 TICKET_IN_USE (retire it instead). */
    async remove(eventId: string, ticketId: string): Promise<void> {
        await apiClient.delete(ticketPath(eventId, ticketId));
    },
};

export const ticketKeys = {
    list: (eventId: string) => ['organizer', 'events', 'detail', eventId, 'tickets'] as const,
};
