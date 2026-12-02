import type { AuthUser } from '~features/auth/types';

export const adminRole = 'Admin';

/** Whether to offer the admin pages. Only shapes navigation: the API checks the role on every call. */
export const isAdmin = (user: Pick<AuthUser, 'roles'> | null | undefined): boolean =>
    user?.roles.includes(adminRole) ?? false;
