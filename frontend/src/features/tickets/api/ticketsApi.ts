import { apiClient } from '@/lib/apiClient';
import type { Ticket, TicketDetail } from '../types';

export const ticketsApi = {
    async listForBooking(bookingId: string): Promise<Ticket[]> {
        const { data } = await apiClient.get<Ticket[]>(
            `/bookings/${encodeURIComponent(bookingId)}/tickets`,
        );
        return data;
    },

    async get(code: string): Promise<TicketDetail> {
        const { data } = await apiClient.get<TicketDetail>(`/tickets/${encodeURIComponent(code)}`);
        return data;
    },
};

export const ticketKeys = {
    all: ['tickets'] as const,
    forBooking: (bookingId: string) => ['tickets', 'booking', bookingId] as const,
    detail: (code: string) => ['tickets', 'detail', code] as const,
};
