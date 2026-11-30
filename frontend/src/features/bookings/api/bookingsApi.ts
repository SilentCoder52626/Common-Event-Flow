import { apiClient } from '@/lib/apiClient';
import type {
    Booking,
    BookingDetail,
    BookingPage,
    CreateBookingRequest,
    PublicAttendeeForm,
    Quote,
    SelectedLine,
} from '../types';

export const bookingsApi = {
    /** The server's price for a selection. Never reserves anything. */
    async quote(eventId: string, lines: SelectedLine[]): Promise<Quote> {
        const { data } = await apiClient.post<Quote>(
            `/events/${encodeURIComponent(eventId)}/quote`,
            { lines },
        );
        return data;
    },

    async getAttendeeForm(eventId: string): Promise<PublicAttendeeForm> {
        const { data } = await apiClient.get<PublicAttendeeForm>(
            `/events/${encodeURIComponent(eventId)}/attendee-form`,
        );
        return data;
    },

    /**
     * Books places. `idempotencyKey` identifies this checkout: resending with the same key (after a
     * timeout, say) returns the booking already made instead of a second one.
     */
    async create(body: CreateBookingRequest, idempotencyKey: string): Promise<Booking> {
        const { data } = await apiClient.post<Booking>('/bookings', body, {
            headers: { 'Idempotency-Key': idempotencyKey },
        });
        return data;
    },

    async list(page: number, pageSize = 10): Promise<BookingPage> {
        const { data } = await apiClient.get<BookingPage>('/bookings', {
            params: { page, pageSize },
        });
        return data;
    },

    async get(bookingId: string): Promise<BookingDetail> {
        const { data } = await apiClient.get<BookingDetail>(
            `/bookings/${encodeURIComponent(bookingId)}`,
        );
        return data;
    },

    async cancel(bookingId: string, reason: string | null): Promise<BookingDetail> {
        const { data } = await apiClient.post<BookingDetail>(
            `/bookings/${encodeURIComponent(bookingId)}/cancel`,
            {
                reason,
            },
        );
        return data;
    },
};

export const bookingKeys = {
    all: ['bookings'] as const,
    lists: ['bookings', 'list'] as const,
    list: (page: number) => ['bookings', 'list', page] as const,
    detail: (bookingId: string) => ['bookings', 'detail', bookingId] as const,
    quote: (eventId: string, lines: SelectedLine[]) =>
        ['bookings', 'quote', eventId, lines] as const,
    attendeeForm: (eventId: string) => ['bookings', 'attendee-form', eventId] as const,
};
