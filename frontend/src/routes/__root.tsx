import { createRootRouteWithContext } from '@tanstack/react-router';
import type { RouterContext } from '@/app/routerContext';
import { RootLayout } from '~components/AppLayout/RootLayout';
import { NotFoundPage } from '~components/RouteStates/NotFoundPage';
import { RouteErrorPage } from '~components/RouteStates/RouteErrorPage';

export const Route = createRootRouteWithContext<RouterContext>()({
    component: RootLayout,
    notFoundComponent: NotFoundPage,
    errorComponent: RouteErrorPage,
});
