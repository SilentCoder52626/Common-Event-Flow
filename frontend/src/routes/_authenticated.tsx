import { createFileRoute, redirect } from '@tanstack/react-router';

/**
 * Pathless layout for pages that need a signed-in user. Visitors are sent to sign in and brought
 * back afterwards. This only shapes navigation; the API enforces access on every request.
 */
export const Route = createFileRoute('/_authenticated')({
    beforeLoad: ({ context, location }) => {
        if (!context.auth.isAuthenticated) {
            throw redirect({ to: '/login', search: { redirect: location.href } });
        }
    },
});
