import { zodResolver } from '@hookform/resolvers/zod';
import { Alert, Button, Link as MuiLink, Stack, TextField } from '@mui/material';
import { Link, useNavigate } from '@tanstack/react-router';
import React, { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useAuth } from '@/hooks/useAuth';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError, type ApiError } from '@/lib/apiError';
import { safeRedirect } from '../helpers/safeRedirect';
import { AuthErrorCodes } from '../types';
import { AuthCard } from './AuthCard';
import { PasswordField } from './PasswordField';
import { ResendVerificationButton } from './ResendVerificationButton';

const schema = z.object({
    email: z.email('Enter a valid email address'),
    password: z.string().min(1, 'Enter your password'),
});
type LoginForm = z.infer<typeof schema>;

export const LoginPage: React.FC<{ redirect?: string | undefined }> = ({ redirect }) => {
    const auth = useAuth();
    const navigate = useNavigate();
    const { showSuccess } = useMuiSnackbar();
    const [error, setError] = useState<ApiError | null>(null);
    const {
        register,
        handleSubmit,
        getValues,
        formState: { errors, isSubmitting },
    } = useForm<LoginForm>({
        resolver: zodResolver(schema),
        defaultValues: { email: '', password: '' },
    });

    const onSubmit = async (values: LoginForm): Promise<void> => {
        setError(null);
        try {
            const user = await auth.login(values);
            showSuccess(`Welcome back, ${user.name}.`);
            await navigate({ to: safeRedirect(redirect) });
        } catch (e) {
            setError(toApiError(e));
        }
    };

    return (
        <AuthCard
            title='Sign in'
            subtitle='Book events and manage the ones you organize.'
            footer={
                <>
                    New here?{' '}
                    <MuiLink component={Link} to='/register'>
                        Create an account
                    </MuiLink>
                </>
            }
        >
            <Stack component='form' spacing={2.5} noValidate onSubmit={handleSubmit(onSubmit)}>
                {error?.code === AuthErrorCodes.EmailNotConfirmed ? (
                    <Alert
                        severity='warning'
                        action={<ResendVerificationButton email={getValues('email')} />}
                    >
                        {error.message}
                    </Alert>
                ) : (
                    <ApiErrorAlert error={error} />
                )}

                <TextField
                    {...register('email')}
                    label='Email'
                    type='email'
                    autoComplete='email'
                    autoFocus
                    required
                    error={!!errors.email}
                    helperText={errors.email?.message}
                />
                <PasswordField
                    {...register('password')}
                    label='Password'
                    autoComplete='current-password'
                    required
                    error={!!errors.password}
                    helperText={errors.password?.message}
                />
                <MuiLink
                    component={Link}
                    to='/forgot-password'
                    variant='body2'
                    sx={{ alignSelf: 'flex-end' }}
                >
                    Forgot your password?
                </MuiLink>
                <Button type='submit' variant='contained' size='large' disabled={isSubmitting}>
                    {isSubmitting ? 'Signing in…' : 'Sign in'}
                </Button>
            </Stack>
        </AuthCard>
    );
};

export default LoginPage;
