import { apiClient } from '@/lib/apiClient';
import type { PingResponse } from '../types';

export const systemApi = {
    async ping(): Promise<PingResponse> {
        const { data } = await apiClient.get<PingResponse>('/ping');
        return data;
    },
};

export const systemQueryKeys = {
    ping: ['system', 'ping'] as const,
};
