import { ApiError } from './apiError';
import { shouldRetry } from './queryClient';

const error = (status: number): ApiError => new ApiError({ message: 'x', status, code: 'X' });

describe('shouldRetry', () => {
    it('retries transient failures up to the limit', () => {
        expect(shouldRetry(0, error(503))).toBe(true);
        expect(shouldRetry(1, error(0))).toBe(true);
        expect(shouldRetry(2, error(503))).toBe(false);
    });

    it('never retries client errors or unknown errors', () => {
        expect(shouldRetry(0, error(400))).toBe(false);
        expect(shouldRetry(0, error(404))).toBe(false);
        expect(shouldRetry(0, new Error('boom'))).toBe(false);
    });
});
