import { createFileRoute, redirect } from '@tanstack/react-router';
import { z } from 'zod';
import { LoginPage } from '~features/auth/components/LoginPage';
import { safeRedirect } from '~features/auth/helpers/safeRedirect';

export const Route = createFileRoute('/login')({
    validateSearch: z.object({ redirect: z.string().optional() }),
    beforeLoad: ({ context, search }) => {
        if (context.auth.isAuthenticated) {
            throw redirect({ to: safeRedirect(search.redirect) });
        }
    },
    component: function LoginRoute() {
        const { redirect: target } = Route.useSearch();
        return <LoginPage redirect={target} />;
    },
});
