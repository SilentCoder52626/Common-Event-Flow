import type { AxiosAdapter } from 'axios';
import { fakeAdapter } from '@/test/fakeAdapter';
import { apiClient, setRefreshHandler } from './apiClient';
import { ApiError } from './apiError';
import { tokenStore } from './tokenStore';

let originalAdapter: AxiosAdapter | undefined;

beforeEach(() => {
    originalAdapter = apiClient.defaults.adapter as AxiosAdapter | undefined;
    tokenStore.clear();
    setRefreshHandler(null);
});

afterEach(() => {
    apiClient.defaults.adapter = originalAdapter;
});

describe('apiClient', () => {
    it('uses the versioned API base path', () => {
        expect(apiClient.defaults.baseURL).toBe('/api/v1');
    });

    it('attaches the bearer token and a safe correlation id', async () => {
        const { adapter, calls } = fakeAdapter(() => ({ status: 200, data: {} }));
        apiClient.defaults.adapter = adapter;
        tokenStore.set('access-1');

        await apiClient.get('/ping');

        expect(calls[0]?.headers.get('Authorization')).toBe('Bearer access-1');
        expect(calls[0]?.headers.get('X-Correlation-ID')).toMatch(/^[a-f0-9]{32}$/);
    });

    it('sends no Authorization header when signed out', async () => {
        const { adapter, calls } = fakeAdapter(() => ({ status: 200, data: {} }));
        apiClient.defaults.adapter = adapter;

        await apiClient.get('/ping');

        expect(calls[0]?.headers.has('Authorization')).toBe(false);
    });

    it('rejects every failure as ApiError', async () => {
        apiClient.defaults.adapter = fakeAdapter(() => ({
            status: 422,
            data: { code: 'TICKET_SOLD_OUT', detail: 'Sold out.' },
        })).adapter;

        await expect(apiClient.get('/bookings')).rejects.toMatchObject({
            name: 'ApiError',
            status: 422,
            code: 'TICKET_SOLD_OUT',
        });
    });

    it('refreshes once on 401 and retries with the new token', async () => {
        const { adapter, calls } = fakeAdapter((config) =>
            config.headers.get('Authorization') === 'Bearer fresh'
                ? { status: 200, data: { ok: true } }
                : { status: 401, data: { code: 'UNAUTHENTICATED' } },
        );
        apiClient.defaults.adapter = adapter;
        tokenStore.set('expired');
        const refresh = vi.fn().mockResolvedValue('fresh');
        setRefreshHandler(refresh);

        const response = await apiClient.get('/users/me');

        expect(response.data).toEqual({ ok: true });
        expect(refresh).toHaveBeenCalledTimes(1);
        expect(tokenStore.get()).toBe('fresh');
        expect(calls).toHaveLength(2);
    });

    it('shares a single refresh between concurrent 401s', async () => {
        apiClient.defaults.adapter = fakeAdapter((config) =>
            config.headers.get('Authorization') === 'Bearer fresh'
                ? { status: 200, data: {} }
                : { status: 401 },
        ).adapter;
        tokenStore.set('expired');
        let resolveRefresh: (token: string) => void = () => undefined;
        const refresh = vi.fn(
            () =>
                new Promise<string>((resolve) => {
                    resolveRefresh = resolve;
                }),
        );
        setRefreshHandler(refresh);

        const requests = Promise.all([
            apiClient.get('/a'),
            apiClient.get('/b'),
            apiClient.get('/c'),
        ]);
        await vi.waitFor(() => expect(refresh).toHaveBeenCalled());
        resolveRefresh('fresh');
        await requests;

        expect(refresh).toHaveBeenCalledTimes(1);
    });

    it('clears the token and fails when refresh is not possible', async () => {
        apiClient.defaults.adapter = fakeAdapter(() => ({
            status: 401,
            data: { code: 'UNAUTHENTICATED' },
        })).adapter;
        tokenStore.set('expired');
        setRefreshHandler(vi.fn().mockResolvedValue(null));

        await expect(apiClient.get('/users/me')).rejects.toBeInstanceOf(ApiError);
        expect(tokenStore.get()).toBeNull();
    });

    it('treats a throwing refresh handler as a failed refresh', async () => {
        apiClient.defaults.adapter = fakeAdapter(() => ({ status: 401 })).adapter;
        setRefreshHandler(vi.fn().mockRejectedValue(new Error('refresh endpoint down')));

        await expect(apiClient.get('/users/me')).rejects.toMatchObject({ status: 401 });
    });

    it('does not refresh when the request opts out or after one retry', async () => {
        const { adapter, calls } = fakeAdapter(() => ({ status: 401 }));
        apiClient.defaults.adapter = adapter;
        const refresh = vi.fn().mockResolvedValue('still-rejected');
        setRefreshHandler(refresh);

        await expect(
            apiClient.post('/auth/login', {}, { skipAuthRefresh: true }),
        ).rejects.toMatchObject({
            status: 401,
        });
        expect(refresh).not.toHaveBeenCalled();

        await expect(apiClient.get('/users/me')).rejects.toMatchObject({ status: 401 });
        expect(refresh).toHaveBeenCalledTimes(1); // retried once, then gave up: no loop
        expect(calls).toHaveLength(3);
    });
});
