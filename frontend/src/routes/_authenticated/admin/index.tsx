import { createFileRoute, redirect } from '@tanstack/react-router';

/** Categories are the only admin page so far; users, events and the audit log follow (Phase 9.6). */
export const Route = createFileRoute('/_authenticated/admin/')({
    beforeLoad: () => {
        throw redirect({ to: '/admin/categories', replace: true });
    },
});
