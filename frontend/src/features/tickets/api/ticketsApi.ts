import { apiClient } from '@/lib/apiClient';
import type { Page } from '~features/organizer/types';
import type { MyTicket, Ticket, TicketDetail } from '../types';

export const ticketsApi = {
    async listForBooking(bookingId: string): Promise<Ticket[]> {
        const { data } = await apiClient.get<Ticket[]>(
            `/bookings/${encodeURIComponent(bookingId)}/tickets`,
        );
        return data;
    },

    async listMine(page: number, pageSize = 20): Promise<Page<MyTicket>> {
        const { data } = await apiClient.get<Page<MyTicket>>('/tickets', {
            params: { page, pageSize },
        });
        return data;
    },

    async get(code: string): Promise<TicketDetail> {
        const { data } = await apiClient.get<TicketDetail>(`/tickets/${encodeURIComponent(code)}`);
        return data;
    },
};

export const ticketKeys = {
    all: ['tickets'] as const,
    mine: (page: number) => ['tickets', 'mine', page] as const,
    forBooking: (bookingId: string) => ['tickets', 'booking', bookingId] as const,
    detail: (code: string) => ['tickets', 'detail', code] as const,
};
