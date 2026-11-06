import { apiClient } from '@/lib/apiClient';
import type { Profile, Session, UpdateProfileRequest } from '../types';

export const accountApi = {
    async getProfile(): Promise<Profile> {
        const { data } = await apiClient.get<Profile>('/users/me');
        return data;
    },

    async updateProfile(body: UpdateProfileRequest): Promise<Profile> {
        const { data } = await apiClient.put<Profile>('/users/me', body);
        return data;
    },

    async listSessions(): Promise<Session[]> {
        const { data } = await apiClient.get<Session[]>('/users/me/sessions');
        return data;
    },

    async revokeSession(sessionId: string): Promise<void> {
        await apiClient.delete(`/users/me/sessions/${encodeURIComponent(sessionId)}`);
    },
};

export const accountQueryKeys = {
    profile: ['account', 'profile'] as const,
    sessions: ['account', 'sessions'] as const,
};
