import CheckCircleOutline from '@mui/icons-material/CheckCircleOutline';
import { Alert, Button, CircularProgress, Stack, TextField } from '@mui/material';
import { useMutation } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import React, { useEffect, useRef, useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useAuth } from '@/hooks/useAuth';
import { authApi } from '../api/authApi';
import { AuthCard } from './AuthCard';
import { ResendVerificationButton } from './ResendVerificationButton';

interface VerifyEmailPageProps {
    userId?: string | undefined;
    token?: string | undefined;
}

/** Opened from the link in the verification email; confirms the address straight away. */
export const VerifyEmailPage: React.FC<VerifyEmailPageProps> = ({ userId, token }) => {
    const { isAuthenticated } = useAuth();
    const [email, setEmail] = useState('');
    const started = useRef(false);
    const verify = useMutation({
        mutationFn: (body: { userId: string; token: string }) => authApi.verifyEmail(body),
    });

    useEffect(() => {
        // Once per page view (StrictMode mounts effects twice in development).
        if (!started.current && userId && token) {
            started.current = true;
            verify.mutate({ userId, token });
        }
    }, [userId, token, verify]);

    if (!userId || !token) {
        return (
            <AuthCard
                title='Link incomplete'
                subtitle='This confirmation link is missing information. Request a new one.'
            >
                <ResendForm email={email} onEmailChange={setEmail} />
            </AuthCard>
        );
    }

    if (verify.isSuccess) {
        return (
            <AuthCard title='Email confirmed' subtitle='Your account is ready.'>
                <Stack direction='row' spacing={1.5} alignItems='center'>
                    <CheckCircleOutline color='success' aria-hidden />
                    <span>You can now sign in and book events.</span>
                </Stack>
                <Button
                    component={Link}
                    to={isAuthenticated ? '/' : '/login'}
                    variant='contained'
                    size='large'
                >
                    {isAuthenticated ? 'Continue' : 'Sign in'}
                </Button>
            </AuthCard>
        );
    }

    if (verify.isError) {
        return (
            <AuthCard
                title='Link not valid'
                subtitle='Links expire after 24 hours. Request a new one below.'
            >
                <ApiErrorAlert error={verify.error} />
                <ResendForm email={email} onEmailChange={setEmail} />
            </AuthCard>
        );
    }

    return (
        <AuthCard title='Confirming your email…'>
            <Stack alignItems='center' role='status' aria-live='polite'>
                <CircularProgress aria-label='Confirming email' />
            </Stack>
        </AuthCard>
    );
};

const ResendForm: React.FC<{ email: string; onEmailChange: (value: string) => void }> = ({
    email,
    onEmailChange,
}) => (
    <Stack spacing={1.5}>
        <TextField
            label='Your email'
            type='email'
            autoComplete='email'
            value={email}
            onChange={(e) => onEmailChange(e.target.value)}
        />
        <Alert
            severity='info'
            icon={false}
            action={<ResendVerificationButton email={email.trim()} />}
        >
            We will send a fresh link if the account still needs confirming.
        </Alert>
    </Stack>
);

export default VerifyEmailPage;
