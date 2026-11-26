import { zodResolver } from '@hookform/resolvers/zod';
import {
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogContentText,
    DialogTitle,
    Stack,
    TextField,
} from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import React from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useAuth } from '@/hooks/useAuth';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { applyServerFieldErrors } from '@/lib/forms';
import { organizerProfileApi, organizerProfileKeys } from '../api/organizerProfileApi';

const schema = z.object({
    displayName: z
        .string()
        .trim()
        .min(2, 'At least 2 characters')
        .max(100, 'At most 100 characters'),
    description: z.string().trim().max(2000, 'At most 2,000 characters'),
    publicEmail: z
        .string()
        .trim()
        .max(256)
        .refine((v) => v === '' || /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v), 'Enter an email address'),
    websiteUrl: z
        .string()
        .trim()
        .max(500)
        .refine(
            (v) => v === '' || /^https?:\/\/\S+\.\S+/i.test(v),
            'Enter a web address (https://…)',
        ),
});
type ProfileForm = z.infer<typeof schema>;
const fields = ['displayName', 'description', 'publicEmail', 'websiteUrl'] as const;
const orNull = (v: string): string | null => (v.trim() === '' ? null : v.trim());

/**
 * Creates the organizer profile that public event pages show ("Organized by …"). Publishing needs
 * one. More fields (logo, phone, social links) can be added from the API later.
 */
export const OrganizerProfileDialog: React.FC<{ open: boolean; onClose: () => void }> = ({
    open,
    onClose,
}) => {
    const queryClient = useQueryClient();
    const { user } = useAuth();
    const { showSuccess } = useMuiSnackbar();
    const {
        register,
        handleSubmit,
        setError,
        formState: { errors },
    } = useForm<ProfileForm>({
        resolver: zodResolver(schema),
        defaultValues: {
            displayName: user?.name ?? '',
            description: '',
            publicEmail: '',
            websiteUrl: '',
        },
    });

    const create = useMutation({
        mutationFn: (v: ProfileForm) =>
            organizerProfileApi.create({
                displayName: v.displayName.trim(),
                description: orNull(v.description),
                logoUrl: null,
                publicEmail: orNull(v.publicEmail),
                publicPhone: null,
                websiteUrl: orNull(v.websiteUrl),
                socialLinks: [],
            }),
        onSuccess: (profile) => {
            queryClient.setQueryData(organizerProfileKeys.mine, profile);
            showSuccess('Organizer profile created.');
            onClose();
        },
        onError: (error) => {
            applyServerFieldErrors(toApiError(error), setError, fields);
        },
    });
    const generalError =
        create.error && Object.keys(toApiError(create.error).fieldErrors).length === 0
            ? create.error
            : null;

    return (
        <Dialog
            open={open}
            onClose={onClose}
            fullWidth
            maxWidth='sm'
            aria-labelledby='org-profile-title'
        >
            <Stack component='form' noValidate onSubmit={handleSubmit((v) => create.mutate(v))}>
                <DialogTitle id='org-profile-title'>Your organizer profile</DialogTitle>
                <DialogContent>
                    <Stack spacing={2.5} sx={{ pt: 1 }}>
                        <DialogContentText>
                            Attendees see this on your public event pages. Use your organization’s
                            name or your own.
                        </DialogContentText>
                        <ApiErrorAlert error={generalError} />
                        <TextField
                            {...register('displayName')}
                            label='Organizer name'
                            required
                            autoFocus
                            error={!!errors.displayName}
                            helperText={errors.displayName?.message}
                        />
                        <TextField
                            {...register('description')}
                            label='About (optional)'
                            multiline
                            minRows={3}
                            error={!!errors.description}
                            helperText={errors.description?.message}
                        />
                        <TextField
                            {...register('publicEmail')}
                            label='Public contact email (optional)'
                            type='email'
                            error={!!errors.publicEmail}
                            helperText={
                                errors.publicEmail?.message ??
                                'Shown publicly. Your sign-in email is never shown.'
                            }
                        />
                        <TextField
                            {...register('websiteUrl')}
                            label='Website (optional)'
                            type='url'
                            error={!!errors.websiteUrl}
                            helperText={errors.websiteUrl?.message}
                        />
                    </Stack>
                </DialogContent>
                <DialogActions>
                    <Button onClick={onClose} disabled={create.isPending}>
                        Not now
                    </Button>
                    <Button type='submit' variant='contained' disabled={create.isPending}>
                        {create.isPending ? 'Saving…' : 'Create profile'}
                    </Button>
                </DialogActions>
            </Stack>
        </Dialog>
    );
};

export default OrganizerProfileDialog;
