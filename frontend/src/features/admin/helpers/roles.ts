import type { AuthUser } from '~features/auth/types';
import type { PlatformRole } from '../types';

export const adminRole = 'Admin';
export const superAdminRole = 'SuperAdmin';

/** Highest first, as the server ranks them: an account's role is the highest it holds. */
const ranked: PlatformRole[] = ['SuperAdmin', 'Admin', 'User'];

/** The one role an account has; "User" when the token lists none. */
export const roleOf = (user: Pick<AuthUser, 'roles'> | null | undefined): PlatformRole =>
    ranked.find((r) => user?.roles.includes(r)) ?? 'User';

/**
 * Whether to offer the admin pages. Only shapes navigation: the API checks the role in the
 * database on every call.
 */
export const isAdmin = (user: Pick<AuthUser, 'roles'> | null | undefined): boolean =>
    roleOf(user) !== 'User';

/** Whether to offer role changes; the API allows them to super administrators only. */
export const isSuperAdmin = (user: Pick<AuthUser, 'roles'> | null | undefined): boolean =>
    roleOf(user) === 'SuperAdmin';
