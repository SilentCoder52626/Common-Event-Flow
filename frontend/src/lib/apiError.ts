import { isAxiosError } from 'axios';
import { z } from 'zod';

/**
 * Error shape returned by every backend error response (RFC 9457 Problem Details plus
 * `code` and `traceId`; see backend ApiProblems). Parsed defensively because a proxy or
 * gateway may return something else entirely.
 */
const problemDetailsSchema = z.object({
    status: z.number().optional(),
    title: z.string().optional(),
    detail: z.string().optional(),
    code: z.string().optional(),
    traceId: z.string().optional(),
    errors: z.record(z.string(), z.array(z.string())).optional(),
});

export const ClientErrorCodes = {
    Network: 'NETWORK_ERROR',
    Timeout: 'TIMEOUT',
    Cancelled: 'CANCELLED',
    Unknown: 'UNKNOWN_ERROR',
} as const;

/** The single error type thrown by the API client. Branch on `code`, never on `message`. */
export class ApiError extends Error {
    readonly status: number;
    readonly code: string;
    readonly traceId: string | undefined;
    /** Field-level validation messages, keyed by request property name. */
    readonly fieldErrors: Record<string, string[]>;

    constructor(options: {
        message: string;
        status: number;
        code: string;
        traceId?: string | undefined;
        fieldErrors?: Record<string, string[]> | undefined;
    }) {
        super(options.message);
        this.name = 'ApiError';
        this.status = options.status;
        this.code = options.code;
        this.traceId = options.traceId;
        this.fieldErrors = options.fieldErrors ?? {};
    }

    /** True for 5xx and network failures, which are worth retrying. */
    get isTransient(): boolean {
        return this.status === 0 || this.status >= 500;
    }
}

const fallbackMessage = (status: number): string =>
    status >= 500
        ? 'Something went wrong on our side. Please try again.'
        : 'The request could not be completed.';

/** Converts anything thrown by axios (or elsewhere) into an {@link ApiError}. */
export function toApiError(error: unknown): ApiError {
    if (error instanceof ApiError) {
        return error;
    }

    if (isAxiosError(error)) {
        if (error.code === 'ERR_CANCELED') {
            return new ApiError({
                message: 'The request was cancelled.',
                status: 0,
                code: ClientErrorCodes.Cancelled,
            });
        }

        if (!error.response) {
            const timedOut = error.code === 'ECONNABORTED' || error.code === 'ETIMEDOUT';
            return new ApiError({
                message: timedOut
                    ? 'The server took too long to respond.'
                    : 'Cannot reach the server. Check your connection and try again.',
                status: 0,
                code: timedOut ? ClientErrorCodes.Timeout : ClientErrorCodes.Network,
            });
        }

        const { status, data } = error.response;
        const parsed = problemDetailsSchema.safeParse(data);
        const problem = parsed.success ? parsed.data : {};

        return new ApiError({
            message: problem.detail ?? problem.title ?? fallbackMessage(status),
            status,
            code: problem.code ?? ClientErrorCodes.Unknown,
            traceId: problem.traceId ?? error.response.headers['x-correlation-id'],
            fieldErrors: problem.errors,
        });
    }

    return new ApiError({
        message: error instanceof Error ? error.message : 'Unexpected error.',
        status: 0,
        code: ClientErrorCodes.Unknown,
    });
}
