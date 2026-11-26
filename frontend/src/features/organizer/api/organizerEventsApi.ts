import { apiClient } from '@/lib/apiClient';
import type { CreateEventRequest, OrganizerEvent, OrganizerEventSummary, Page } from '../types';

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
};

export const organizerEventKeys = {
    all: ['organizer', 'events'] as const,
    lists: () => [...organizerEventKeys.all, 'list'] as const,
    list: (page: number) => [...organizerEventKeys.lists(), page] as const,
    detail: (eventId: string) => [...organizerEventKeys.all, 'detail', eventId] as const,
};
