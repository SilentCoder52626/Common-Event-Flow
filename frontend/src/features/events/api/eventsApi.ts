import { apiClient } from '@/lib/apiClient';
import type { Page } from '~features/organizer/types';
import type {
    EventAvailability,
    EventCard,
    EventListing,
    EventSearchQuery,
    OrganizerEventsPeriod,
    PublicEvent,
    PublicOrganizer,
} from '../types';

/** Public event endpoints (no sign-in needed). */
export const eventsApi = {
    /** 404 for drafts and unpublished events. Never cached by the server: it changes with every booking. */
    async getAvailability(eventId: string): Promise<EventAvailability> {
        const { data } = await apiClient.get<EventAvailability>(
            `/events/${encodeURIComponent(eventId)}/availability`,
        );
        return data;
    },

    /** Published events matching the filters, soonest first. 400 names each bad filter. */
    async search(query: EventSearchQuery): Promise<Page<EventCard>> {
        const { data } = await apiClient.get<Page<EventCard>>('/events', { params: query });
        return data;
    },

    /** The public page. 404 for drafts, unpublished events and unknown slugs. */
    async getBySlug(slug: string): Promise<PublicEvent> {
        const { data } = await apiClient.get<PublicEvent>(`/events/${encodeURIComponent(slug)}`);
        return data;
    },

    /** A short home-page list. */
    async list(listing: EventListing, limit = 8): Promise<EventCard[]> {
        const { data } = await apiClient.get<{ items: EventCard[] }>(`/events/${listing}`, {
            params: { limit },
        });
        return data.items;
    },
};

/** Public organizer pages. */
export const publicOrganizersApi = {
    /** 404 when the organizer does not exist or their account is not active. */
    async get(organizerId: string): Promise<PublicOrganizer> {
        const { data } = await apiClient.get<PublicOrganizer>(
            `/organizers/${encodeURIComponent(organizerId)}`,
        );
        return data;
    },

    async listEvents(
        organizerId: string,
        period: OrganizerEventsPeriod,
        page: number,
        pageSize = 12,
    ): Promise<Page<EventCard>> {
        const { data } = await apiClient.get<Page<EventCard>>(
            `/organizers/${encodeURIComponent(organizerId)}/events`,
            { params: { period, page, pageSize } },
        );
        return data;
    },
};

export const eventsQueryKeys = {
    availability: (eventId: string) => ['events', eventId, 'availability'] as const,
    search: (query: EventSearchQuery) => ['events', 'search', query] as const,
    page: (slug: string) => ['events', 'page', slug] as const,
    listing: (listing: EventListing) => ['events', 'listing', listing] as const,
    organizer: (organizerId: string) => ['organizers', organizerId] as const,
    organizerEvents: (organizerId: string, period: OrganizerEventsPeriod, page: number) =>
        ['organizers', organizerId, 'events', period, page] as const,
};
