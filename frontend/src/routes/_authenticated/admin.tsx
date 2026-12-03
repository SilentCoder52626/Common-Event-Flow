import { createFileRoute, notFound } from '@tanstack/react-router';
import { AdminLayout } from '~features/admin/components/AdminLayout';
import { isAdmin } from '~features/admin/helpers/roles';

/**
 * The admin pages. Anyone else gets the ordinary "not found" page, so the area is not advertised.
 * This only shapes navigation: the API refuses every admin call without the role.
 */
export const Route = createFileRoute('/_authenticated/admin')({
    beforeLoad: ({ context }) => {
        if (!isAdmin(context.auth.user)) throw notFound();
    },
    component: AdminLayout,
});
