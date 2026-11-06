import { zodResolver } from '@hookform/resolvers/zod';
import { Alert, Button, Stack } from '@mui/material';
import { Link } from '@tanstack/react-router';
import React, { useState } from 'react';
import { useForm, useWatch } from 'react-hook-form';
import { z } from 'zod';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { toApiError, type ApiError } from '@/lib/apiError';
import { applyServerFieldErrors } from '@/lib/forms';
import { authApi } from '../api/authApi';
import { newPasswordSchema } from '../helpers/passwordPolicy';
import { AuthErrorCodes } from '../types';
import { AuthCard } from './AuthCard';
import { PasswordChecklist } from './PasswordChecklist';
import { PasswordField } from './PasswordField';

const schema = z
    .object({ newPassword: newPasswordSchema, confirmPassword: z.string() })
    .refine((v) => v.newPassword === v.confirmPassword, {
        path: ['confirmPassword'],
        message: 'Passwords do not match',
    });
type ResetForm = z.infer<typeof schema>;

interface ResetPasswordPageProps {
    userId?: string | undefined;
    token?: string | undefined;
}

export const ResetPasswordPage: React.FC<ResetPasswordPageProps> = ({ userId, token }) => {
    const [done, setDone] = useState(false);
    const [error, setError] = useState<ApiError | null>(null);
    const {
        register,
        handleSubmit,
        control,
        setError: setFieldError,
        formState: { errors, isSubmitting },
    } = useForm<ResetForm>({
        resolver: zodResolver(schema),
        defaultValues: { newPassword: '', confirmPassword: '' },
    });
    const passwordValue = useWatch({ control, name: 'newPassword' });

    if (!userId || !token) {
        return (
            <AuthCard title='Link incomplete' subtitle='This reset link is missing information.'>
                <Button component={Link} to='/forgot-password' variant='contained'>
                    Request a new link
                </Button>
            </AuthCard>
        );
    }

    if (done) {
        return (
            <AuthCard
                title='Password changed'
                subtitle='For your security, every device has been signed out.'
            >
                <Button component={Link} to='/login' variant='contained' size='large'>
                    Sign in with your new password
                </Button>
            </AuthCard>
        );
    }

    const onSubmit = async (values: ResetForm): Promise<void> => {
        setError(null);
        try {
            await authApi.resetPassword({ userId, token, newPassword: values.newPassword });
            setDone(true);
        } catch (e) {
            const apiError = toApiError(e);
            if (!applyServerFieldErrors(apiError, setFieldError, ['newPassword'])) {
                setError(apiError);
            }
        }
    };

    return (
        <AuthCard title='Choose a new password'>
            <Stack component='form' spacing={2.5} noValidate onSubmit={handleSubmit(onSubmit)}>
                {error?.code === AuthErrorCodes.InvalidOrExpiredToken ? (
                    <Alert
                        severity='error'
                        action={
                            <Button
                                component={Link}
                                to='/forgot-password'
                                color='inherit'
                                size='small'
                            >
                                New link
                            </Button>
                        }
                    >
                        This reset link has expired or was already used.
                    </Alert>
                ) : (
                    <ApiErrorAlert error={error} />
                )}
                <PasswordField
                    {...register('newPassword')}
                    label='New password'
                    autoComplete='new-password'
                    autoFocus
                    required
                    error={!!errors.newPassword}
                    helperText={errors.newPassword?.message}
                    slotProps={{ htmlInput: { 'aria-describedby': 'new-password-rules' } }}
                />
                <PasswordChecklist id='new-password-rules' password={passwordValue} />
                <PasswordField
                    {...register('confirmPassword')}
                    label='Confirm new password'
                    autoComplete='new-password'
                    required
                    error={!!errors.confirmPassword}
                    helperText={errors.confirmPassword?.message}
                />
                <Button type='submit' variant='contained' size='large' disabled={isSubmitting}>
                    {isSubmitting ? 'Saving…' : 'Change password'}
                </Button>
            </Stack>
        </AuthCard>
    );
};

export default ResetPasswordPage;
