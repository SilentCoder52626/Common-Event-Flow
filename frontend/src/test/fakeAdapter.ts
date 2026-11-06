import {
    AxiosError,
    AxiosHeaders,
    type AxiosAdapter,
    type AxiosResponse,
    type InternalAxiosRequestConfig,
} from 'axios';

export type FakeReply =
    { status: number; data?: unknown; headers?: Record<string, string> } | 'network-error';

/**
 * Axios adapter that answers from a handler instead of the network, so the real interceptors run.
 * Mirrors axios' own behaviour of rejecting non-2xx responses with an AxiosError.
 */
export function fakeAdapter(
    handler: (config: InternalAxiosRequestConfig) => FakeReply | Promise<FakeReply>,
): { adapter: AxiosAdapter; calls: InternalAxiosRequestConfig[] } {
    const calls: InternalAxiosRequestConfig[] = [];

    const adapter: AxiosAdapter = async (config) => {
        calls.push(config);
        const reply = await handler(config);

        if (reply === 'network-error') {
            throw new AxiosError('Network Error', AxiosError.ERR_NETWORK, config, {});
        }

        const response: AxiosResponse = {
            data: reply.data,
            status: reply.status,
            statusText: String(reply.status),
            headers: new AxiosHeaders(reply.headers ?? {}),
            config,
        };

        if (reply.status >= 400) {
            throw new AxiosError(
                `Request failed with status code ${reply.status}`,
                reply.status >= 500 ? AxiosError.ERR_BAD_RESPONSE : AxiosError.ERR_BAD_REQUEST,
                config,
                {},
                response,
            );
        }
        return response;
    };

    return { adapter, calls };
}
