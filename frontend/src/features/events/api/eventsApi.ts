import { apiClient } from '@/lib/apiClient';
import type { EventAvailability } from '../types';

/** Public event endpoints (no sign-in needed). */
export const eventsApi = {
    /** 404 for drafts and unpublished events. Never cached by the server: it changes with every booking. */
    async getAvailability(eventId: string): Promise<EventAvailability> {
        const { data } = await apiClient.get<EventAvailability>(
            `/events/${encodeURIComponent(eventId)}/availability`,
        );
        return data;
    },
};

export const eventsQueryKeys = {
    availability: (eventId: string) => ['events', eventId, 'availability'] as const,
};
