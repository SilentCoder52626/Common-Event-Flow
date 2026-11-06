import { zodResolver } from '@hookform/resolvers/zod';
import VerifiedOutlined from '@mui/icons-material/VerifiedOutlined';
import { Button, Card, CardContent, Chip, Stack, TextField, Typography } from '@mui/material';
import { useMutation, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import React from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useAuth } from '@/hooks/useAuth';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { applyServerFieldErrors } from '@/lib/forms';
import { accountApi, accountQueryKeys } from '../api/accountApi';

const schema = z.object({
    name: z.string().trim().min(1, 'Enter your name').max(200, 'At most 200 characters'),
    phoneNumber: z
        .string()
        .trim()
        .max(20, 'At most 20 characters')
        .refine(
            (v) => v === '' || /^\+?[0-9(][0-9 ()-]{5,18}[0-9]$/.test(v),
            'Enter digits, optionally starting with + and a country code',
        ),
});
type ProfileForm = z.infer<typeof schema>;

export const ProfileCard: React.FC = () => {
    const queryClient = useQueryClient();
    const { updateUser } = useAuth();
    const { showSuccess } = useMuiSnackbar();
    const { data: profile } = useSuspenseQuery({
        queryKey: accountQueryKeys.profile,
        queryFn: accountApi.getProfile,
    });

    const {
        register,
        handleSubmit,
        reset,
        setError,
        formState: { errors, isDirty },
    } = useForm<ProfileForm>({
        resolver: zodResolver(schema),
        values: { name: profile.name, phoneNumber: profile.phoneNumber ?? '' },
    });

    const save = useMutation({
        mutationFn: (values: ProfileForm) =>
            accountApi.updateProfile({
                name: values.name,
                phoneNumber: values.phoneNumber || null,
            }),
        onSuccess: (updated) => {
            queryClient.setQueryData(accountQueryKeys.profile, updated);
            updateUser({ name: updated.name });
            reset({ name: updated.name, phoneNumber: updated.phoneNumber ?? '' });
            showSuccess('Profile saved.');
        },
        onError: (error) => {
            applyServerFieldErrors(toApiError(error), setError, ['name', 'phoneNumber']);
        },
    });

    const generalError =
        save.error && Object.keys(toApiError(save.error).fieldErrors).length === 0
            ? save.error
            : null;

    return (
        <Card>
            <CardContent>
                <Stack
                    spacing={2.5}
                    component='form'
                    noValidate
                    onSubmit={handleSubmit((v) => save.mutate(v))}
                >
                    <Typography variant='h3' component='h2'>
                        Profile
                    </Typography>
                    <ApiErrorAlert error={generalError} />
                    <Stack
                        direction='row'
                        spacing={1}
                        alignItems='center'
                        flexWrap='wrap'
                        useFlexGap
                    >
                        <Typography>{profile.email}</Typography>
                        {profile.emailConfirmed ? (
                            <Chip
                                size='small'
                                color='success'
                                variant='outlined'
                                icon={<VerifiedOutlined />}
                                label='Verified'
                            />
                        ) : (
                            <Chip
                                size='small'
                                color='warning'
                                variant='outlined'
                                label='Not verified'
                            />
                        )}
                    </Stack>
                    <TextField
                        {...register('name')}
                        label='Full name'
                        autoComplete='name'
                        required
                        error={!!errors.name}
                        helperText={errors.name?.message}
                    />
                    <TextField
                        {...register('phoneNumber')}
                        label='Phone number (optional)'
                        type='tel'
                        autoComplete='tel'
                        error={!!errors.phoneNumber}
                        helperText={
                            errors.phoneNumber?.message ?? 'Used only for booking-related contact.'
                        }
                    />
                    <Stack direction='row' spacing={1.5}>
                        <Button
                            type='submit'
                            variant='contained'
                            disabled={!isDirty || save.isPending}
                        >
                            {save.isPending ? 'Saving…' : 'Save changes'}
                        </Button>
                        <Button
                            type='button'
                            disabled={!isDirty || save.isPending}
                            onClick={() => reset()}
                        >
                            Cancel
                        </Button>
                    </Stack>
                </Stack>
            </CardContent>
        </Card>
    );
};

export default ProfileCard;
