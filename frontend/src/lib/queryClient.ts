import { QueryClient } from '@tanstack/react-query';
import { ApiError } from './apiError';

const MAX_RETRIES = 2;

/**
 * Retries only transient failures (network, 5xx). A 4xx means the request itself is wrong or
 * not allowed, so retrying cannot help.
 */
export function shouldRetry(failureCount: number, error: unknown): boolean {
    return failureCount < MAX_RETRIES && error instanceof ApiError && error.isTransient;
}

export function createQueryClient(): QueryClient {
    return new QueryClient({
        defaultOptions: {
            queries: {
                staleTime: 30_000,
                retry: shouldRetry,
                refetchOnWindowFocus: false,
            },
            mutations: {
                // Booking and payment mutations must never be retried blindly (PRD §16.2).
                retry: false,
            },
        },
    });
}
