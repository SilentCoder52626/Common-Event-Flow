import { apiClient } from '@/lib/apiClient';
import { toApiError } from '@/lib/apiError';
import type { OrganizerProfile, OrganizerProfileRequest } from '../types';

export const organizerProfileApi = {
    /** The signed-in user's organizer profile, or null if they have not created one yet. */
    async getMine(): Promise<OrganizerProfile | null> {
        try {
            const { data } = await apiClient.get<OrganizerProfile>('/organizers/me');
            return data;
        } catch (error) {
            if (toApiError(error).code === 'ORGANIZER_PROFILE_NOT_FOUND') {
                return null;
            }
            throw error;
        }
    },

    async create(body: OrganizerProfileRequest): Promise<OrganizerProfile> {
        const { data } = await apiClient.post<OrganizerProfile>('/organizers/me', body);
        return data;
    },
};

export const organizerProfileKeys = {
    mine: ['organizer', 'profile', 'me'] as const,
};
