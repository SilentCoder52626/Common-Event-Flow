import { ApiError } from '@/lib/apiError';
import { session } from '@/test/renderApp';
import { authApi } from '../api/authApi';
import { refreshSession } from './sessionRefresh';

const apiError = (status: number, code: string): ApiError =>
    new ApiError({ status, code, message: code });

describe('refreshSession', () => {
    it('returns the new session', async () => {
        vi.spyOn(authApi, 'refresh').mockResolvedValue(session());

        await expect(refreshSession()).resolves.toMatchObject({ accessToken: 'access-token-1' });
    });

    it('resolves to null when there is no session', async () => {
        vi.spyOn(authApi, 'refresh').mockRejectedValue(apiError(401, 'INVALID_REFRESH_TOKEN'));

        await expect(refreshSession()).resolves.toBeNull();
    });

    it('retries once when another tab just rotated the cookie', async () => {
        const refresh = vi
            .spyOn(authApi, 'refresh')
            .mockRejectedValueOnce(apiError(401, 'REFRESH_TOKEN_ROTATED'))
            .mockResolvedValueOnce(session());

        await expect(refreshSession()).resolves.toMatchObject({ sessionId: 'session-1' });
        expect(refresh).toHaveBeenCalledTimes(2);
    });

    it('gives up after one retry instead of looping', async () => {
        const refresh = vi
            .spyOn(authApi, 'refresh')
            .mockRejectedValue(apiError(401, 'REFRESH_TOKEN_ROTATED'));

        await expect(refreshSession()).resolves.toBeNull();
        expect(refresh).toHaveBeenCalledTimes(2);
    });

    it('shares one request between concurrent callers in a tab', async () => {
        const refresh = vi.spyOn(authApi, 'refresh').mockResolvedValue(session());

        const [a, b, c] = await Promise.all([refreshSession(), refreshSession(), refreshSession()]);

        expect(refresh).toHaveBeenCalledTimes(1);
        expect(a).toBe(b);
        expect(b).toBe(c);
    });

    it('surfaces server outages instead of pretending the user signed out', async () => {
        vi.spyOn(authApi, 'refresh').mockRejectedValue(apiError(503, 'INTERNAL_ERROR'));

        await expect(refreshSession()).rejects.toMatchObject({ status: 503 });
    });
});
