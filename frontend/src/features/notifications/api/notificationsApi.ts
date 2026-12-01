import { apiClient } from '@/lib/apiClient';
import type { Inbox, InboxItem } from '../types';

export const notificationsApi = {
    async list(page: number, unreadOnly: boolean, pageSize = 20): Promise<Inbox> {
        const { data } = await apiClient.get<Inbox>('/notifications', {
            params: { page, pageSize, ...(unreadOnly ? { unread: true } : {}) },
        });
        return data;
    },

    async unreadCount(): Promise<number> {
        const { data } = await apiClient.get<{ count: number }>('/notifications/unread-count');
        return data.count;
    },

    async markRead(id: string): Promise<InboxItem> {
        const { data } = await apiClient.post<InboxItem>(
            `/notifications/${encodeURIComponent(id)}/read`,
            {},
        );
        return data;
    },

    async markAllRead(): Promise<number> {
        const { data } = await apiClient.post<{ marked: number }>('/notifications/read-all', {});
        return data.marked;
    },
};

export const notificationKeys = {
    all: ['notifications'] as const,
    unreadCount: ['notifications', 'unread-count'] as const,
    list: (page: number, unreadOnly: boolean, pageSize: number) =>
        ['notifications', 'list', page, unreadOnly, pageSize] as const,
};
