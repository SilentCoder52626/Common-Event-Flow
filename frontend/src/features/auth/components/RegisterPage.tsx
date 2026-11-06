import { zodResolver } from '@hookform/resolvers/zod';
import MarkEmailReadOutlined from '@mui/icons-material/MarkEmailReadOutlined';
import { Alert, Button, Link as MuiLink, Stack, TextField, Typography } from '@mui/material';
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
import { ResendVerificationButton } from './ResendVerificationButton';

const schema = z.object({
    name: z.string().trim().min(1, 'Enter your name').max(200, 'At most 200 characters'),
    email: z.email('Enter a valid email address').max(256),
    password: newPasswordSchema,
});
type RegisterForm = z.infer<typeof schema>;

export const RegisterPage: React.FC = () => {
    const [error, setError] = useState<ApiError | null>(null);
    const [registeredEmail, setRegisteredEmail] = useState<string | null>(null);
    const {
        register,
        handleSubmit,
        control,
        setError: setFieldError,
        formState: { errors, isSubmitting },
    } = useForm<RegisterForm>({
        resolver: zodResolver(schema),
        defaultValues: { name: '', email: '', password: '' },
    });
    const passwordValue = useWatch({ control, name: 'password' });

    const onSubmit = async (values: RegisterForm): Promise<void> => {
        setError(null);
        try {
            await authApi.register(values);
            setRegisteredEmail(values.email);
        } catch (e) {
            const apiError = toApiError(e);
            if (!applyServerFieldErrors(apiError, setFieldError, ['name', 'email', 'password'])) {
                setError(apiError);
            }
        }
    };

    if (registeredEmail) {
        return (
            <AuthCard
                title='Check your inbox'
                subtitle={
                    <>
                        We sent a confirmation link to <strong>{registeredEmail}</strong>. Open it
                        to finish creating your account.
                    </>
                }
                footer={
                    <>
                        Already confirmed?{' '}
                        <MuiLink component={Link} to='/login'>
                            Sign in
                        </MuiLink>
                    </>
                }
            >
                <Stack direction='row' spacing={1.5} alignItems='center'>
                    <MarkEmailReadOutlined color='primary' aria-hidden />
                    <Typography variant='body2' color='text.secondary'>
                        No email after a few minutes? Check spam, or
                    </Typography>
                    <ResendVerificationButton email={registeredEmail} variant='outlined' />
                </Stack>
            </AuthCard>
        );
    }

    return (
        <AuthCard
            title='Create your account'
            subtitle='One account to book events and to organize your own.'
            footer={
                <>
                    Already have an account?{' '}
                    <MuiLink component={Link} to='/login'>
                        Sign in
                    </MuiLink>
                </>
            }
        >
            <Stack component='form' spacing={2.5} noValidate onSubmit={handleSubmit(onSubmit)}>
                {error?.code === AuthErrorCodes.EmailAlreadyRegistered ? (
                    <Alert
                        severity='info'
                        action={
                            <Button component={Link} to='/login' color='inherit' size='small'>
                                Log in
                            </Button>
                        }
                    >
                        {error.message}
                    </Alert>
                ) : (
                    <ApiErrorAlert error={error} />
                )}

                <TextField
                    {...register('name')}
                    label='Full name'
                    autoComplete='name'
                    autoFocus
                    required
                    error={!!errors.name}
                    helperText={errors.name?.message}
                />
                <TextField
                    {...register('email')}
                    label='Email'
                    type='email'
                    autoComplete='email'
                    required
                    error={!!errors.email}
                    helperText={errors.email?.message}
                />
                <PasswordField
                    {...register('password')}
                    label='Password'
                    autoComplete='new-password'
                    required
                    error={!!errors.password}
                    helperText={errors.password?.message}
                    slotProps={{ htmlInput: { 'aria-describedby': 'password-rules' } }}
                />
                <PasswordChecklist id='password-rules' password={passwordValue} />
                <Button type='submit' variant='contained' size='large' disabled={isSubmitting}>
                    {isSubmitting ? 'Creating account…' : 'Create account'}
                </Button>
            </Stack>
        </AuthCard>
    );
};

export default RegisterPage;
