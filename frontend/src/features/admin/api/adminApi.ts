import { apiClient } from '@/lib/apiClient';
import type { AdminCategory, CategoryInput } from '../types';

export const adminApi = {
    async listCategories(): Promise<AdminCategory[]> {
        const { data } = await apiClient.get<AdminCategory[]>('/admin/categories');
        return data;
    },

    async createCategory(input: CategoryInput): Promise<AdminCategory> {
        const { data } = await apiClient.post<AdminCategory>('/admin/categories', input);
        return data;
    },

    async updateCategory(id: string, input: CategoryInput): Promise<AdminCategory> {
        const { data } = await apiClient.put<AdminCategory>(
            `/admin/categories/${encodeURIComponent(id)}`,
            input,
        );
        return data;
    },
};

export const adminKeys = {
    categories: ['admin', 'categories'] as const,
};
