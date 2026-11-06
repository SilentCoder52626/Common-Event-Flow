import { toApiError } from '@/lib/apiError';
import { authApi } from '../api/authApi';
import { AuthErrorCodes, type AuthResponse } from '../types';

const LOCK_NAME = 'eventflow-auth-refresh';
const ROTATED_RETRY_DELAY_MS = 250;

let inFlight: Promise<AuthResponse | null> | null = null;

const delay = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms));

/**
 * All tabs share one refresh cookie, and each refresh rotates it. Serialising refreshes across
 * tabs (Web Locks) means a tab that waits uses the cookie the previous tab just received, instead
 * of racing with the old one. Browsers without Web Locks fall back to the server's
 * REFRESH_TOKEN_ROTATED answer plus one retry.
 */
async function withCrossTabLock<T>(work: () => Promise<T>): Promise<T> {
    const locks = typeof navigator === 'undefined' ? undefined : navigator.locks;
    return locks?.request ? locks.request(LOCK_NAME, work) : work();
}

async function refreshOnce(): Promise<AuthResponse | null> {
    for (let attempt = 0; attempt < 2; attempt++) {
        try {
            return await authApi.refresh();
        } catch (error) {
            const apiError = toApiError(error);
            if (apiError.code === AuthErrorCodes.RefreshTokenRotated && attempt === 0) {
                await delay(ROTATED_RETRY_DELAY_MS); // let the winning tab's new cookie land
                continue;
            }
            if (apiError.status === 401 || apiError.status === 403) {
                return null; // no session (or it ended): signed out
            }
            throw apiError;
        }
    }
    return null;
}

/**
 * Exchanges the refresh cookie for a new access token. Resolves to null when there is no valid
 * session. Concurrent callers in this tab (React StrictMode, parallel 401s) share one request.
 */
export function refreshSession(): Promise<AuthResponse | null> {
    inFlight ??= withCrossTabLock(refreshOnce).finally(() => {
        inFlight = null;
    });
    return inFlight;
}
