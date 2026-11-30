import { apiClient } from '@/lib/apiClient';
import type { AttendeeFormRequest, OrganizerAttendeeForm } from '../types';

const path = (eventId: string): string =>
    `/organizer/events/${encodeURIComponent(eventId)}/attendee-form`;

export const attendeeFormApi = {
    async get(eventId: string): Promise<OrganizerAttendeeForm> {
        const { data } = await apiClient.get<OrganizerAttendeeForm>(path(eventId));
        return data;
    },

    /** Replaces the whole form; 409 STALE_VERSION if `body.version` is no longer current. */
    async replace(eventId: string, body: AttendeeFormRequest): Promise<OrganizerAttendeeForm> {
        const { data } = await apiClient.put<OrganizerAttendeeForm>(path(eventId), body);
        return data;
    },
};

export const attendeeFormKeys = {
    detail: (eventId: string) => ['organizer', 'events', eventId, 'attendee-form'] as const,
};
