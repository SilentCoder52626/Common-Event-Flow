import { createMemoryHistory } from '@tanstack/react-router';
import { render, screen, type RenderResult } from '@testing-library/react';
import { AppProviders } from '@/app/AppProviders';
import { AppRouter } from '@/app/AppRouter';
import { createAppRouter, type AppRouterInstance } from '@/app/router';
import { ApiError } from '@/lib/apiError';
import { createQueryClient } from '@/lib/queryClient';
import { authApi } from '~features/auth/api/authApi';
import type { AuthResponse, AuthUser } from '~features/auth/types';

export const testUser: AuthUser = {
    id: '6f1c2c5e-0000-4000-8000-000000000001',
    email: 'asha@example.com',
    name: 'Asha Rai',
    emailConfirmed: true,
    roles: [],
};

export const session = (user: AuthUser = testUser): AuthResponse => ({
    accessToken: 'access-token-1',
    tokenType: 'Bearer',
    expiresAtUtc: new Date(Date.now() + 15 * 60_000).toISOString(),
    expiresIn: 900,
    sessionId: 'session-1',
    user,
});

export const noSession = (): ApiError =>
    new ApiError({
        status: 401,
        code: 'INVALID_REFRESH_TOKEN',
        message: 'Your session has ended.',
    });

/**
 * Renders the whole app (providers, router, guards) at a URL, as a browser would. The silent
 * sign-in on load is controlled with `signedIn` (as `user`, default {@link testUser}); other API
 * calls are mocked by each test.
 */
export async function renderApp(
    url: string,
    { signedIn = false, user = testUser }: { signedIn?: boolean; user?: AuthUser } = {},
): Promise<RenderResult & { router: AppRouterInstance }> {
    if (signedIn) {
        vi.spyOn(authApi, 'refresh').mockResolvedValue(session(user));
    } else {
        vi.spyOn(authApi, 'refresh').mockRejectedValue(noSession());
    }

    const queryClient = createQueryClient();
    queryClient.setDefaultOptions({ queries: { retry: false } });
    const router = createAppRouter(queryClient, createMemoryHistory({ initialEntries: [url] }));

    const result = render(
        <AppProviders queryClient={queryClient}>
            <AppRouter router={router} />
        </AppProviders>,
    );
    // Wait for the silent sign-in to settle and the first route to render.
    await screen.findByRole('main');
    return { ...result, router };
}
