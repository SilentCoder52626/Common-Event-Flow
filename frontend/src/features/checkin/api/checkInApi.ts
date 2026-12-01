import { apiClient } from '@/lib/apiClient';
import type { Page } from '~features/organizer/types';
import type {
    CheckIn,
    CheckInCandidate,
    CheckInInput,
    CheckInResult,
    CheckInSummary,
} from '../types';

const base = (eventId: string): string =>
    `/organizer/events/${encodeURIComponent(eventId)}/check-ins`;

export const checkInApi = {
    async checkIn(eventId: string, input: CheckInInput): Promise<CheckInResult> {
        const { data } = await apiClient.post<CheckInResult>(base(eventId), input);
        return data;
    },

    async search(eventId: string, q: string): Promise<CheckInCandidate[]> {
        const { data } = await apiClient.get<CheckInCandidate[]>(`${base(eventId)}/search`, {
            params: { q },
        });
        return data;
    },

    async list(eventId: string, page = 1, pageSize = 10): Promise<Page<CheckIn>> {
        const { data } = await apiClient.get<Page<CheckIn>>(base(eventId), {
            params: { page, pageSize },
        });
        return data;
    },

    async summary(eventId: string): Promise<CheckInSummary> {
        const { data } = await apiClient.get<CheckInSummary>(`${base(eventId)}/summary`);
        return data;
    },

    async reverse(eventId: string, checkInId: string, reason: string): Promise<CheckIn> {
        const { data } = await apiClient.post<CheckIn>(
            `${base(eventId)}/${encodeURIComponent(checkInId)}/reverse`,
            { reason },
        );
        return data;
    },
};

export const checkInKeys = {
    all: (eventId: string) => ['check-ins', eventId] as const,
    summary: (eventId: string) => ['check-ins', eventId, 'summary'] as const,
    recent: (eventId: string) => ['check-ins', eventId, 'recent'] as const,
    search: (eventId: string, q: string) => ['check-ins', eventId, 'search', q] as const,
};
