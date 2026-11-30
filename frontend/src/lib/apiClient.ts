import axios, { type AxiosError, type InternalAxiosRequestConfig } from 'axios';
import { toApiError } from './apiError';
import { serverClock } from './serverClock';
import { tokenStore } from './tokenStore';

declare module 'axios' {
    interface AxiosRequestConfig {
        /** Skip the automatic refresh-and-retry on 401 (used by the auth endpoints themselves). */
        skipAuthRefresh?: boolean;
    }
}

interface RetriableConfig extends InternalAxiosRequestConfig {
    _authRetried?: boolean;
}

/** Returns a new access token, or null if the session cannot be refreshed. */
export type RefreshHandler = () => Promise<string | null>;

const CORRELATION_HEADER = 'X-Correlation-ID';

let refreshHandler: RefreshHandler | null = null;
let refreshInFlight: Promise<string | null> | null = null;

/** Registered by the auth feature (Phase 1.7). Until then, a 401 simply fails. */
export function setRefreshHandler(handler: RefreshHandler | null): void {
    refreshHandler = handler;
}

/** Many requests can fail with 401 at once; they all share one refresh call. */
function refreshAccessToken(): Promise<string | null> {
    if (!refreshHandler) {
        return Promise.resolve(null);
    }
    refreshInFlight ??= refreshHandler()
        .catch(() => null)
        .finally(() => {
            refreshInFlight = null;
        });
    return refreshInFlight;
}

const newCorrelationId = (): string => crypto.randomUUID().replaceAll('-', '');

/**
 * Shared HTTP client. Paths are relative to `/api/v1`, e.g. `apiClient.get('/ping')`.
 * Every failure is rejected as an `ApiError`.
 */
export const apiClient = axios.create({
    baseURL: '/api/v1',
    timeout: 15_000,
    headers: { Accept: 'application/json' },
});

apiClient.interceptors.request.use((config) => {
    const token = tokenStore.get();
    if (token && !config.headers.has('Authorization')) {
        config.headers.set('Authorization', `Bearer ${token}`);
    }
    // Lets support match a user-reported error to server logs (backend echoes this ID).
    if (!config.headers.has(CORRELATION_HEADER)) {
        config.headers.set(CORRELATION_HEADER, newCorrelationId());
    }
    return config;
});

apiClient.interceptors.response.use(
    (response) => {
        serverClock.observe(response.headers['date'] as string | undefined);
        return response;
    },
    async (error: AxiosError) => {
        const config = error.config as RetriableConfig | undefined;
        const canRefresh =
            error.response?.status === 401 &&
            config !== undefined &&
            !config.skipAuthRefresh &&
            !config._authRetried;

        if (canRefresh) {
            config._authRetried = true;
            const newToken = await refreshAccessToken();
            if (newToken) {
                tokenStore.set(newToken);
                config.headers.set('Authorization', `Bearer ${newToken}`);
                return apiClient.request(config);
            }
            tokenStore.clear();
        }

        throw toApiError(error);
    },
);
