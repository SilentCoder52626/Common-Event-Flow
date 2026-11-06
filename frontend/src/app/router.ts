import { createRouter, type RouterHistory } from '@tanstack/react-router';
import type { QueryClient } from '@tanstack/react-query';
import { routeTree } from '@/routeTree.gen';
import type { RouterContext } from './routerContext';

export function createAppRouter(queryClient: QueryClient, history?: RouterHistory) {
    return createRouter({
        routeTree,
        ...(history ? { history } : {}),
        // `auth` is a placeholder here: <AppRouter> passes the real value on every render, and
        // renders the router only once the session is known, so routes never see this one.
        context: { queryClient, auth: undefined as unknown as RouterContext['auth'] },
        defaultPreload: 'intent',
        // Loader data is cached by TanStack Query, so the router does not cache it twice.
        defaultPreloadStaleTime: 0,
        scrollRestoration: true,
    });
}

export type AppRouterInstance = ReturnType<typeof createAppRouter>;

declare module '@tanstack/react-router' {
    interface Register {
        router: AppRouterInstance;
    }
}
