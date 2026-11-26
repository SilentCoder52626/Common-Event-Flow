import { apiClient } from '@/lib/apiClient';
import type { Category } from '../types';

export const catalogApi = {
    async listCategories(): Promise<Category[]> {
        const { data } = await apiClient.get<Category[]>('/categories');
        return data;
    },
};

export const catalogQueryKeys = {
    // Categories change rarely; callers may cache them for a long time.
    categories: ['catalog', 'categories'] as const,
};
