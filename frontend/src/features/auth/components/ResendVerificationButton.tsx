import { Button } from '@mui/material';
import { useMutation } from '@tanstack/react-query';
import React from 'react';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { authApi } from '../api/authApi';

/** Asks the server to email a new confirmation link. The reply never reveals whether the account exists. */
export const ResendVerificationButton: React.FC<{
    email: string;
    variant?: 'text' | 'outlined';
}> = ({ email, variant = 'text' }) => {
    const { showInfo, showError } = useMuiSnackbar();
    const resend = useMutation({
        mutationFn: () => authApi.resendVerification(email),
        onSuccess: (result) => showInfo(result.message),
        onError: (error) => showError(toApiError(error).message),
    });

    return (
        <Button
            color='inherit'
            size='small'
            variant={variant}
            disabled={!email || resend.isPending}
            onClick={() => resend.mutate()}
        >
            {resend.isPending ? 'Sending…' : resend.isSuccess ? 'Sent' : 'Send a new link'}
        </Button>
    );
};

export default ResendVerificationButton;
