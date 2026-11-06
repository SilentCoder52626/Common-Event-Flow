import { createFileRoute } from '@tanstack/react-router';
import { z } from 'zod';
import { VerifyEmailPage } from '~features/auth/components/VerifyEmailPage';

// Opened from the verification email: /verify-email?userId=…&token=…
export const Route = createFileRoute('/verify-email')({
    validateSearch: z.object({ userId: z.string().optional(), token: z.string().optional() }),
    component: function VerifyEmailRoute() {
        const { userId, token } = Route.useSearch();
        return <VerifyEmailPage userId={userId} token={token} />;
    },
});
