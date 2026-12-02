import { testUser } from '@/test/renderApp';
import type { AuthUser } from '~features/auth/types';
import type { AdminCategory } from '../types';

export const adminUser: AuthUser = { ...testUser, roles: ['Admin'] };

export const category = (overrides: Partial<AdminCategory> = {}): AdminCategory => ({
    id: 'cat-tech',
    name: 'Technology',
    slug: 'technology',
    description: 'Meetups, talks and hack nights.',
    sortOrder: 10,
    isActive: true,
    createdAtUtc: '2026-11-25T10:00:00Z',
    updatedAtUtc: null,
    ...overrides,
});
