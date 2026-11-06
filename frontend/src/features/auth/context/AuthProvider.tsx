import { useQueryClient } from '@tanstack/react-query';
import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { setRefreshHandler } from '@/lib/apiClient';
import { tokenStore } from '@/lib/tokenStore';
import { authApi } from '../api/authApi';
import { refreshSession } from '../helpers/sessionRefresh';
import type { AuthResponse, AuthUser, LoginRequest } from '../types';
import { AuthContext, type AuthContextValue, type AuthStatus } from './authContext';

const CHANNEL_NAME = 'eventflow-auth';
/** Refresh this long before the access token expires, so requests never meet an expired token. */
const REFRESH_AHEAD_SECONDS = 60;
const MIN_REFRESH_DELAY_SECONDS = 10;

type CrossTabMessage = { type: 'signed-in' } | { type: 'signed-out' };

interface AuthState {
    status: AuthStatus;
    user: AuthUser | null;
}

/**
 * Owns the signed-in session:
 * - on page load, signs in silently with the refresh cookie (no password needed);
 * - renews the short-lived access token shortly before it expires, and on any 401;
 * - keeps tabs in sync: signing in or out in one tab updates the others.
 * The access token lives only in memory (tokenStore); the refresh token is an HttpOnly cookie.
 */
export const AuthProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
    const queryClient = useQueryClient();
    const [state, setState] = useState<AuthState>({ status: 'loading', user: null });
    const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
    const channel = useRef<BroadcastChannel | null>(null);
    const refreshRef = useRef<() => Promise<string | null>>(() => Promise.resolve(null));

    const clearTimer = (): void => {
        if (timer.current !== undefined) {
            clearTimeout(timer.current);
            timer.current = undefined;
        }
    };

    const signedOut = useCallback((): void => {
        clearTimer();
        tokenStore.clear();
        queryClient.clear(); // drop any cached private data
        setState({ status: 'anonymous', user: null });
    }, [queryClient]);

    const applySession = useCallback((session: AuthResponse): void => {
        tokenStore.set(session.accessToken);
        setState({ status: 'authenticated', user: session.user });
        clearTimer();
        const delaySeconds = Math.max(
            session.expiresIn - REFRESH_AHEAD_SECONDS,
            MIN_REFRESH_DELAY_SECONDS,
        );
        timer.current = setTimeout(() => void refreshRef.current(), delaySeconds * 1000);
    }, []);

    const refresh = useCallback(async (): Promise<string | null> => {
        try {
            const session = await refreshSession();
            if (session) {
                applySession(session);
                return session.accessToken;
            }
        } catch {
            // Network or server trouble: treat as signed out for now rather than hanging.
        }
        signedOut();
        return null;
    }, [applySession, signedOut]);

    // Keep the latest refresh function reachable from timers and the API client's 401 handler.
    // Declared before the effect below, so it has run by the time that effect starts.
    useEffect(() => {
        refreshRef.current = refresh;
    }, [refresh]);

    // Silent sign-in on load, and registration of the API client's 401 handler.
    useEffect(() => {
        setRefreshHandler(() => refreshRef.current());
        void refreshRef.current();
        return () => {
            setRefreshHandler(null);
            clearTimer();
        };
    }, []);

    // Cross-tab sync.
    useEffect(() => {
        if (typeof BroadcastChannel === 'undefined') {
            return undefined;
        }
        const bc = new BroadcastChannel(CHANNEL_NAME);
        channel.current = bc;
        bc.onmessage = (event: MessageEvent<CrossTabMessage>) => {
            if (event.data.type === 'signed-out') {
                signedOut();
            } else if (event.data.type === 'signed-in') {
                void refreshRef.current();
            }
        };
        return () => {
            bc.close();
            channel.current = null;
        };
    }, [signedOut]);

    const login = useCallback(
        async (credentials: LoginRequest): Promise<AuthUser> => {
            const session = await authApi.login(credentials);
            queryClient.clear(); // never show the previous user's cached data
            applySession(session);
            channel.current?.postMessage({ type: 'signed-in' } satisfies CrossTabMessage);
            return session.user;
        },
        [applySession, queryClient],
    );

    const logout = useCallback(async (): Promise<void> => {
        try {
            await authApi.logout();
        } catch {
            // Sign out locally even if the server is unreachable; the session expires on its own.
        }
        signedOut();
        channel.current?.postMessage({ type: 'signed-out' } satisfies CrossTabMessage);
    }, [signedOut]);

    const updateUser = useCallback((changes: Partial<Pick<AuthUser, 'name'>>): void => {
        setState((current) =>
            current.user ? { ...current, user: { ...current.user, ...changes } } : current,
        );
    }, []);

    const value = useMemo<AuthContextValue>(
        () => ({
            status: state.status,
            isAuthenticated: state.status === 'authenticated',
            user: state.user,
            login,
            logout,
            updateUser,
        }),
        [state, login, logout, updateUser],
    );

    return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
};

export default AuthProvider;
