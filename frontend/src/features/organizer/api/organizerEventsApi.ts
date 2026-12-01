import { apiClient } from '@/lib/apiClient';
import type {
    CreateEventRequest,
    OrganizerEvent,
    OrganizerEventSummary,
    Page,
    SetLocationRequest,
    UpdateEventRequest,
} from '../types';

export const MY_EVENTS_PAGE_SIZE = 20;

const eventPath = (eventId: string): string => `/organizer/events/${encodeURIComponent(eventId)}`;

export const organizerEventsApi = {
    async list(page: number, pageSize = MY_EVENTS_PAGE_SIZE): Promise<Page<OrganizerEventSummary>> {
        const { data } = await apiClient.get<Page<OrganizerEventSummary>>('/organizer/events', {
            params: { page, pageSize },
        });
        return data;
    },

    async get(eventId: string): Promise<OrganizerEvent> {
        const { data } = await apiClient.get<OrganizerEvent>(eventPath(eventId));
        return data;
    },

    async create(body: CreateEventRequest): Promise<OrganizerEvent> {
        const { data } = await apiClient.post<OrganizerEvent>('/organizer/events', body);
        return data;
    },

    /** 409 STALE_VERSION if the event changed since `body.version` was read. */
    async update(eventId: string, body: UpdateEventRequest): Promise<OrganizerEvent> {
        const { data } = await apiClient.put<OrganizerEvent>(eventPath(eventId), body);
        return data;
    },

    async setLocation(eventId: string, body: SetLocationRequest): Promise<OrganizerEvent> {
        const { data } = await apiClient.put<OrganizerEvent>(
            `${eventPath(eventId)}/location`,
            body,
        );
        return data;
    },

    /** 422 EVENT_NOT_PUBLISHABLE lists every blocker in `fieldErrors.publish`. */
    async publish(eventId: string): Promise<OrganizerEvent> {
        const { data } = await apiClient.post<OrganizerEvent>(`${eventPath(eventId)}/publish`, {});
        return data;
    },

    async unpublish(eventId: string): Promise<OrganizerEvent> {
        const { data } = await apiClient.post<OrganizerEvent>(
            `${eventPath(eventId)}/unpublish`,
            {},
        );
        return data;
    },

    async cancel(eventId: string, reason: string): Promise<OrganizerEvent> {
        const { data } = await apiClient.post<OrganizerEvent>(`${eventPath(eventId)}/cancel`, {
            reason,
        });
        return data;
    },

    async complete(eventId: string): Promise<OrganizerEvent> {
        const { data } = await apiClient.post<OrganizerEvent>(`${eventPath(eventId)}/complete`, {});
        return data;
    },
};

/** GET /organizer/events/{id}/cancellation: how cancelling the event's bookings and refunds is going. */
export interface CancellationProgress {
    eventCancelled: boolean;
    bookingsRemaining: number;
    bookingsCancelled: number;
    refundsInProgress: number;
    refundsSucceeded: number;
    refundsFailed: number;
    refunded: { currencyCode: string; amount: number }[];
    needsAttention: number;
}

export const cancellationApi = {
    async progress(eventId: string): Promise<CancellationProgress> {
        const { data } = await apiClient.get<CancellationProgress>(
            `/organizer/events/${encodeURIComponent(eventId)}/cancellation`,
        );
        return data;
    },
};

export const organizerEventKeys = {
    all: ['organizer', 'events'] as const,
    lists: () => [...organizerEventKeys.all, 'list'] as const,
    list: (page: number) => [...organizerEventKeys.lists(), page] as const,
    detail: (eventId: string) => [...organizerEventKeys.all, 'detail', eventId] as const,
    cancellation: (eventId: string) =>
        [...organizerEventKeys.all, 'cancellation', eventId] as const,
};
