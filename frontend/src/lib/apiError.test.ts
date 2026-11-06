import {
    AxiosError,
    AxiosHeaders,
    type AxiosResponse,
    type InternalAxiosRequestConfig,
} from 'axios';
import { ApiError, ClientErrorCodes, toApiError } from './apiError';

const config = { headers: new AxiosHeaders() } as InternalAxiosRequestConfig;

function httpError(
    status: number,
    data: unknown,
    headers: Record<string, string> = {},
): AxiosError {
    const response: AxiosResponse = {
        status,
        statusText: '',
        data,
        headers: new AxiosHeaders(headers),
        config,
    };
    return new AxiosError('failed', AxiosError.ERR_BAD_REQUEST, config, {}, response);
}

describe('toApiError', () => {
    it('maps backend problem details to code, message, trace id and field errors', () => {
        const error = toApiError(
            httpError(400, {
                status: 400,
                title: 'One or more validation errors occurred.',
                code: 'VALIDATION_FAILED',
                traceId: 'trace-1',
                errors: { email: ['Email is required.'] },
            }),
        );

        expect(error).toBeInstanceOf(ApiError);
        expect(error.status).toBe(400);
        expect(error.code).toBe('VALIDATION_FAILED');
        expect(error.message).toBe('One or more validation errors occurred.');
        expect(error.traceId).toBe('trace-1');
        expect(error.fieldErrors).toEqual({ email: ['Email is required.'] });
    });

    it('prefers detail over title for the message', () => {
        const error = toApiError(
            httpError(422, {
                title: 'Business rule violation',
                detail: 'Ticket sold out.',
                code: 'TICKET_SOLD_OUT',
            }),
        );
        expect(error.message).toBe('Ticket sold out.');
        expect(error.code).toBe('TICKET_SOLD_OUT');
    });

    it('falls back safely when the body is not problem details', () => {
        const error = toApiError(
            httpError(502, '<html>Bad gateway</html>', { 'x-correlation-id': 'from-header' }),
        );

        expect(error.code).toBe(ClientErrorCodes.Unknown);
        expect(error.message).toMatch(/something went wrong/i);
        expect(error.traceId).toBe('from-header');
        expect(error.isTransient).toBe(true);
    });

    it('reports network failures as transient with status 0', () => {
        const error = toApiError(
            new AxiosError('Network Error', AxiosError.ERR_NETWORK, config, {}),
        );

        expect(error.status).toBe(0);
        expect(error.code).toBe(ClientErrorCodes.Network);
        expect(error.isTransient).toBe(true);
    });

    it('distinguishes timeouts and cancellations', () => {
        expect(
            toApiError(new AxiosError('timeout', AxiosError.ECONNABORTED, config, {})).code,
        ).toBe(ClientErrorCodes.Timeout);
        expect(toApiError(new AxiosError('canceled', AxiosError.ERR_CANCELED, config)).code).toBe(
            ClientErrorCodes.Cancelled,
        );
    });

    it('treats 4xx as not transient', () => {
        expect(toApiError(httpError(404, { code: 'NOT_FOUND' })).isTransient).toBe(false);
    });

    it('returns an existing ApiError unchanged and wraps unknown values', () => {
        const original = new ApiError({ message: 'x', status: 409, code: 'CONFLICT' });
        expect(toApiError(original)).toBe(original);
        expect(toApiError('boom').code).toBe(ClientErrorCodes.Unknown);
    });
});
