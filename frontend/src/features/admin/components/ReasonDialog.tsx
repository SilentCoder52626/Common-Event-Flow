import { zodResolver } from '@hookform/resolvers/zod';
import {
    Alert,
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogTitle,
    Stack,
    TextField,
    Typography,
} from '@mui/material';
import { useMutation } from '@tanstack/react-query';
import React, { useId } from 'react';
import {
    useForm,
    useWatch,
    type Control,
    type FieldErrors,
    type Path,
    type UseFormRegister,
} from 'react-hook-form';
import { z } from 'zod';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { toApiError } from '@/lib/apiError';
import { applyServerFieldErrors } from '@/lib/forms';
import { reasonField, reasonMax } from '../helpers/reason';

const schema = z.object({ reason: reasonField });
type ReasonForm = z.infer<typeof schema>;

/** The reason box, with how much is left; shared by every dialog that asks for one. */
export function ReasonInput<T extends { reason: string }>({
    register,
    control,
    errors,
    helper,
    autoFocus,
}: {
    register: UseFormRegister<T>;
    control: Control<T>;
    errors: FieldErrors<T>;
    helper: string;
    autoFocus?: boolean;
}): React.ReactElement {
    const name = 'reason' as Path<T>;
    const value = useWatch({ control, name }) as string | undefined;
    const error = errors.reason?.message;
    return (
        <TextField
            {...register(name)}
            label='Reason'
            required
            multiline
            minRows={3}
            autoFocus={autoFocus}
            error={!!error}
            helperText={
                typeof error === 'string'
                    ? error
                    : `${helper} ${(value ?? '').trim().length}/${reasonMax}`
            }
            slotProps={{ htmlInput: { maxLength: reasonMax } }}
        />
    );
}

interface ReasonDialogProps<T> {
    title: string;
    /** What will happen, in plain words, before anyone confirms. */
    consequence: React.ReactNode;
    confirmLabel: string;
    pendingLabel: string;
    destructive?: boolean;
    /** Who sees the reason besides the audit log, e.g. "the organizer is sent it". */
    reasonHelp?: string;
    submit: (reason: string) => Promise<T>;
    onDone: (result: T) => void;
    onClose: () => void;
}

/** Confirms a consequential action and takes its reason. Mount it only while open. */
export function ReasonDialog<T>({
    title,
    consequence,
    confirmLabel,
    pendingLabel,
    destructive = false,
    reasonHelp = 'Kept in the audit log.',
    submit,
    onDone,
    onClose,
}: ReasonDialogProps<T>): React.ReactElement {
    const titleId = useId();
    const {
        register,
        control,
        handleSubmit,
        setError,
        formState: { errors },
    } = useForm<ReasonForm>({ resolver: zodResolver(schema), defaultValues: { reason: '' } });
    const run = useMutation({
        mutationFn: (v: ReasonForm) => submit(v.reason.trim()),
        onSuccess: onDone,
        onError: (error) => {
            applyServerFieldErrors(toApiError(error), setError, ['reason']);
        },
    });
    const generalError = run.error && !toApiError(run.error).fieldErrors.reason ? run.error : null;

    return (
        <Dialog
            open
            onClose={run.isPending ? undefined : onClose}
            fullWidth
            maxWidth='sm'
            aria-labelledby={titleId}
        >
            <Stack component='form' noValidate onSubmit={handleSubmit((v) => run.mutate(v))}>
                <DialogTitle id={titleId}>{title}</DialogTitle>
                <DialogContent>
                    <Stack spacing={2.5} sx={{ pt: 1 }}>
                        {destructive ? (
                            <Alert severity='warning'>{consequence}</Alert>
                        ) : (
                            <Typography>{consequence}</Typography>
                        )}
                        <ApiErrorAlert error={generalError} />
                        <ReasonInput
                            register={register}
                            control={control}
                            errors={errors}
                            helper={reasonHelp}
                            autoFocus
                        />
                    </Stack>
                </DialogContent>
                <DialogActions>
                    <Button onClick={onClose} disabled={run.isPending}>
                        Cancel
                    </Button>
                    <Button
                        type='submit'
                        variant='contained'
                        color={destructive ? 'error' : 'primary'}
                        disabled={run.isPending}
                    >
                        {run.isPending ? pendingLabel : confirmLabel}
                    </Button>
                </DialogActions>
            </Stack>
        </Dialog>
    );
}

export default ReasonDialog;
