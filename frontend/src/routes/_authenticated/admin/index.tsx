import { createFileRoute, redirect } from '@tanstack/react-router';

/** The admin area opens on what needs a person. */
export const Route = createFileRoute('/_authenticated/admin/')({
    beforeLoad: () => {
        throw redirect({ to: '/admin/attention', replace: true });
    },
});
