import { apiClient } from '@/lib/apiClient';
import type { Media, PolicyRequest, EventPolicy } from '../types';

const eventPath = (eventId: string): string => `/organizer/events/${encodeURIComponent(eventId)}`;

const asForm = (file: File): FormData => {
    const form = new FormData();
    form.append('file', file);
    return form;
};

export const eventMediaApi = {
    /** Replaces the cover. 400 INVALID_IMAGE, 413 PAYLOAD_TOO_LARGE, 429 RATE_LIMITED. */
    async setCover(eventId: string, file: File): Promise<Media> {
        const { data } = await apiClient.put<Media>(`${eventPath(eventId)}/cover`, asForm(file));
        return data;
    },

    async removeCover(eventId: string): Promise<void> {
        await apiClient.delete(`${eventPath(eventId)}/cover`);
    },

    /** 422 GALLERY_FULL once the gallery has its maximum number of images. */
    async addToGallery(eventId: string, file: File): Promise<Media> {
        const { data } = await apiClient.post<Media>(`${eventPath(eventId)}/gallery`, asForm(file));
        return data;
    },

    async removeFromGallery(eventId: string, mediaId: string): Promise<void> {
        await apiClient.delete(`${eventPath(eventId)}/gallery/${encodeURIComponent(mediaId)}`);
    },
};

export const eventPolicyApi = {
    /** Creates the next policy version; 409 STALE_VERSION if `body.version` is no longer current. */
    async update(eventId: string, body: PolicyRequest): Promise<EventPolicy> {
        const { data } = await apiClient.put<EventPolicy>(`${eventPath(eventId)}/policy`, body);
        return data;
    },
};
