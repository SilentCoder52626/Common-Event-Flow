import { apiClient } from '@/lib/apiClient';
import type { EventSlot, SlotRequest } from '../types';

const slotsPath = (eventId: string): string =>
    `/organizer/events/${encodeURIComponent(eventId)}/slots`;
const slotPath = (eventId: string, slotId: string): string =>
    `${slotsPath(eventId)}/${encodeURIComponent(slotId)}`;

export const slotsApi = {
    async list(eventId: string): Promise<EventSlot[]> {
        const { data } = await apiClient.get<EventSlot[]>(slotsPath(eventId));
        return data;
    },

    async create(eventId: string, body: SlotRequest): Promise<EventSlot> {
        const { data } = await apiClient.post<EventSlot>(slotsPath(eventId), body);
        return data;
    },

    /** 409 STALE_VERSION if changed since `version` was read; 409 CAPACITY_BELOW_BOOKED on unsafe cuts. */
    async update(
        eventId: string,
        slotId: string,
        body: SlotRequest,
        version: string,
    ): Promise<EventSlot> {
        const { data } = await apiClient.put<EventSlot>(slotPath(eventId, slotId), {
            ...body,
            version,
        });
        return data;
    },

    /** Stops new bookings; existing ones stay valid. Reopen by updating the status to Open. */
    async close(eventId: string, slotId: string): Promise<EventSlot> {
        const { data } = await apiClient.post<EventSlot>(`${slotPath(eventId, slotId)}/close`, {});
        return data;
    },

    /** Final; attendees see the reason (10-500 characters). */
    async cancel(eventId: string, slotId: string, reason: string): Promise<EventSlot> {
        const { data } = await apiClient.post<EventSlot>(`${slotPath(eventId, slotId)}/cancel`, {
            reason,
        });
        return data;
    },

    /** Only before the event's first publication; afterwards 409 SLOT_IN_USE. */
    async remove(eventId: string, slotId: string): Promise<void> {
        await apiClient.delete(slotPath(eventId, slotId));
    },
};

export const slotKeys = {
    list: (eventId: string) => ['organizer', 'events', 'detail', eventId, 'slots'] as const,
};
