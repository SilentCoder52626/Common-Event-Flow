import { apiClient } from '@/lib/apiClient';
import type { Category, Currency } from '../types';

export const catalogApi = {
    async listCategories(): Promise<Category[]> {
        const { data } = await apiClient.get<Category[]>('/categories');
        return data;
    },

    async listCurrencies(): Promise<Currency[]> {
        const { data } = await apiClient.get<Currency[]>('/currencies');
        return data;
    },
};

export const catalogQueryKeys = {
    // Categories change rarely; callers may cache them for a long time.
    categories: ['catalog', 'categories'] as const,
    currencies: ['catalog', 'currencies'] as const,
};
