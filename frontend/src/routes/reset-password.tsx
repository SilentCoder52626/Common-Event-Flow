import { createFileRoute } from '@tanstack/react-router';
import { z } from 'zod';
import { ResetPasswordPage } from '~features/auth/components/ResetPasswordPage';

// Opened from the reset email: /reset-password?userId=…&token=…
export const Route = createFileRoute('/reset-password')({
    validateSearch: z.object({ userId: z.string().optional(), token: z.string().optional() }),
    component: function ResetPasswordRoute() {
        const { userId, token } = Route.useSearch();
        return <ResetPasswordPage userId={userId} token={token} />;
    },
});
