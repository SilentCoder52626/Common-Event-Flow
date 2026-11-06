import { zodResolver } from '@hookform/resolvers/zod';
import { Alert, Button, Link as MuiLink, Stack, TextField } from '@mui/material';
import { useMutation } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import React from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { authApi } from '../api/authApi';
import { AuthCard } from './AuthCard';

const schema = z.object({ email: z.email('Enter a valid email address') });
type ForgotForm = z.infer<typeof schema>;

export const ForgotPasswordPage: React.FC = () => {
    const request = useMutation({ mutationFn: (email: string) => authApi.forgotPassword(email) });
    const {
        register,
        handleSubmit,
        formState: { errors },
    } = useForm<ForgotForm>({ resolver: zodResolver(schema), defaultValues: { email: '' } });

    return (
        <AuthCard
            title='Reset your password'
            subtitle='Enter your account email and we will send you a reset link.'
            footer={
                <MuiLink component={Link} to='/login'>
                    Back to sign in
                </MuiLink>
            }
        >
            {request.isSuccess ? (
                // Same message whether or not the account exists (the server never says).
                <Alert severity='success'>{request.data.message} The link expires in 1 hour.</Alert>
            ) : (
                <Stack
                    component='form'
                    spacing={2.5}
                    noValidate
                    onSubmit={handleSubmit((values) => request.mutate(values.email))}
                >
                    <ApiErrorAlert error={request.error} />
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
                    <Button
                        type='submit'
                        variant='contained'
                        size='large'
                        disabled={request.isPending}
                    >
                        {request.isPending ? 'Sending…' : 'Send reset link'}
                    </Button>
                </Stack>
            )}
        </AuthCard>
    );
};

export default ForgotPasswordPage;
