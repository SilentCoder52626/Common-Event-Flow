import { createFileRoute } from '@tanstack/react-router';
import { UserDetailPage } from '~features/admin/components/UserDetailPage';

export const Route = createFileRoute('/_authenticated/admin/users/$userId')({
    component: function UserRoute() {
        const { userId } = Route.useParams();
        return <UserDetailPage key={userId} userId={userId} />;
    },
});
