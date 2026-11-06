import { createContext } from 'react';
import type { AuthUser, LoginRequest } from '../types';

export type AuthStatus = 'loading' | 'authenticated' | 'anonymous';

export interface AuthContextValue {
    /** 'loading' only while the first silent sign-in (refresh cookie) is in progress. */
    status: AuthStatus;
    isAuthenticated: boolean;
    user: AuthUser | null;
    login: (credentials: LoginRequest) => Promise<AuthUser>;
    logout: () => Promise<void>;
    /** Updates the cached user after a profile change. */
    updateUser: (changes: Partial<Pick<AuthUser, 'name'>>) => void;
}

export const AuthContext = createContext<AuthContextValue | null>(null);
