import { zodResolver } from '@hookform/resolvers/zod';
import {
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogTitle,
    FormControlLabel,
    Radio,
    RadioGroup,
    Stack,
    Typography,
} from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import React, { useId } from 'react';
import { Controller, useForm, useWatch } from 'react-hook-form';
import { z } from 'zod';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { applyServerFieldErrors } from '@/lib/forms';
import { adminApi, adminKeys } from '../api/adminApi';
import { roleLooks } from '../helpers/labels';
import { reasonField } from '../helpers/reason';
import type { AdminUser, AssignableRole } from '../types';
import { ReasonInput } from './ReasonDialog';

const schema = z.object({ role: z.enum(['User', 'Admin']), reason: reasonField });
type RoleForm = z.infer<typeof schema>;

const choices: { role: AssignableRole; says: string }[] = [
    { role: 'User', says: 'Books and organizes events. No access to the admin area.' },
    {
        role: 'Admin',
        says: 'The admin area: accounts, events, bookings, payments, refunds, settings and the audit log.',
    },
];

interface RoleDialogProps {
    user: AdminUser;
    onClose: () => void;
}

/** A super administrator makes an account a regular user or an administrator. Mount only while open. */
export const RoleDialog: React.FC<RoleDialogProps> = ({ user, onClose }) => {
    const titleId = useId();
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const current: AssignableRole = user.role === 'Admin' ? 'Admin' : 'User';
    const {
        register,
        control,
        handleSubmit,
        setError,
        formState: { errors },
    } = useForm<RoleForm>({
        resolver: zodResolver(schema),
        defaultValues: { role: current, reason: '' },
    });
    const chosen = useWatch({ control, name: 'role' });

    const save = useMutation({
        mutationFn: (v: RoleForm) => adminApi.setUserRole(user.id, v.role, v.reason.trim()),
        onSuccess: (updated) => {
            queryClient.setQueryData(adminKeys.user(user.id), updated);
            void queryClient.invalidateQueries({ queryKey: adminKeys.userLists });
            void queryClient.invalidateQueries({ queryKey: adminKeys.auditAll });
            showSuccess(
                `${user.name} is now ${updated.user.role === 'Admin' ? 'an administrator' : 'a regular user'}.`,
            );
            onClose();
        },
        onError: (error) => {
            applyServerFieldErrors(toApiError(error), setError, ['role', 'reason']);
        },
    });
    const apiError = save.error ? toApiError(save.error) : null;
    const generalError =
        apiError && Object.keys(apiError.fieldErrors).length === 0 ? save.error : null;

    return (
        <Dialog
            open
            onClose={save.isPending ? undefined : onClose}
            fullWidth
            maxWidth='sm'
            aria-labelledby={titleId}
        >
            <Stack component='form' noValidate onSubmit={handleSubmit((v) => save.mutate(v))}>
                <DialogTitle id={titleId}>Change {user.name}&apos;s role</DialogTitle>
                <DialogContent>
                    <Stack spacing={2.5} sx={{ pt: 1 }}>
                        <ApiErrorAlert error={generalError} />
                        <Controller
                            control={control}
                            name='role'
                            render={({ field }) => (
                                <RadioGroup {...field} aria-label='Role'>
                                    {choices.map((c) => {
                                        const blocked =
                                            c.role === 'Admin' && user.status === 'Suspended';
                                        return (
                                            <FormControlLabel
                                                key={c.role}
                                                value={c.role}
                                                disabled={blocked}
                                                control={<Radio />}
                                                sx={{ alignItems: 'flex-start', mb: 1 }}
                                                label={
                                                    <Stack sx={{ pt: 1 }}>
                                                        <span>
                                                            {roleLooks[c.role].label}
                                                            {c.role === current ? ' (now)' : ''}
                                                        </span>
                                                        <Typography
                                                            variant='body2'
                                                            color='text.secondary'
                                                        >
                                                            {blocked
                                                                ? 'Reinstate the account first.'
                                                                : c.says}
                                                        </Typography>
                                                    </Stack>
                                                }
                                            />
                                        );
                                    })}
                                </RadioGroup>
                            )}
                        />
                        {chosen !== current ? (
                            <Typography>
                                {chosen === 'Admin'
                                    ? 'They get the admin area at their next sign-in, or within 15 minutes.'
                                    : 'They lose admin access straight away; their menu updates within 15 minutes.'}
                            </Typography>
                        ) : null}
                        <ReasonInput
                            register={register}
                            control={control}
                            errors={errors}
                            helper='Kept in the audit log.'
                        />
                    </Stack>
                </DialogContent>
                <DialogActions>
                    <Button onClick={onClose} disabled={save.isPending}>
                        Cancel
                    </Button>
                    <Button
                        type='submit'
                        variant='contained'
                        disabled={save.isPending || chosen === current}
                    >
                        {save.isPending ? 'Saving…' : 'Change role'}
                    </Button>
                </DialogActions>
            </Stack>
        </Dialog>
    );
};

export default RoleDialog;
