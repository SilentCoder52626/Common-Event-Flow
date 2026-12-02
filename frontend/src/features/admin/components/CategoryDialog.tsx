import { zodResolver } from '@hookform/resolvers/zod';
import {
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogTitle,
    FormControlLabel,
    Stack,
    Switch,
    TextField,
} from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import React from 'react';
import { Controller, useForm } from 'react-hook-form';
import { z } from 'zod';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { applyServerFieldErrors } from '@/lib/forms';
import { catalogQueryKeys } from '~features/catalog/api/catalogApi';
import { adminApi, adminKeys } from '../api/adminApi';
import type { AdminCategory } from '../types';

const schema = z.object({
    name: z.string().trim().min(2, 'At least 2 characters').max(60, 'At most 60 characters'),
    slug: z
        .string()
        .trim()
        .max(70, 'At most 70 characters')
        .refine(
            (v) => v === '' || /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(v),
            'Lowercase letters, numbers and single hyphens, like "food-and-drink"',
        ),
    description: z.string().trim().max(300, 'At most 300 characters'),
    sortOrder: z.number({ error: 'Enter a number' }).int('Whole numbers only').min(0).max(10_000),
    isActive: z.boolean(),
});
type CategoryForm = z.infer<typeof schema>;
const fields = ['name', 'slug', 'description', 'sortOrder', 'isActive'] as const;

interface CategoryDialogProps {
    /** The category to edit; null to add one. */
    category: AdminCategory | null;
    /** Where a new category goes by default: after the last one. */
    nextSortOrder: number;
    onClose: () => void;
}

/** Adds or edits a category. Mount it only while open, so its form starts from the given values. */
export const CategoryDialog: React.FC<CategoryDialogProps> = ({
    category,
    nextSortOrder,
    onClose,
}) => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const {
        register,
        control,
        handleSubmit,
        setError,
        formState: { errors },
    } = useForm<CategoryForm>({
        resolver: zodResolver(schema),
        defaultValues: {
            name: category?.name ?? '',
            slug: category?.slug ?? '',
            description: category?.description ?? '',
            sortOrder: category?.sortOrder ?? nextSortOrder,
            isActive: category?.isActive ?? true,
        },
    });

    const save = useMutation({
        mutationFn: (v: CategoryForm) => {
            const input = {
                name: v.name.trim(),
                slug: v.slug.trim() || null,
                description: v.description.trim() || null,
                sortOrder: v.sortOrder,
                isActive: v.isActive,
            };
            return category
                ? adminApi.updateCategory(category.id, input)
                : adminApi.createCategory(input);
        },
        onSuccess: async (saved) => {
            // The public list (filters, the event form) changes with it.
            await Promise.all([
                queryClient.invalidateQueries({ queryKey: adminKeys.categories }),
                queryClient.invalidateQueries({ queryKey: catalogQueryKeys.categories }),
            ]);
            showSuccess(category ? `Saved ${saved.name}.` : `Added ${saved.name}.`);
            onClose();
        },
        onError: (error) => {
            applyServerFieldErrors(toApiError(error), setError, fields);
        },
    });
    const generalError =
        save.error && Object.keys(toApiError(save.error).fieldErrors).length === 0
            ? save.error
            : null;

    return (
        <Dialog open onClose={onClose} fullWidth maxWidth='sm' aria-labelledby='category-title'>
            <Stack component='form' noValidate onSubmit={handleSubmit((v) => save.mutate(v))}>
                <DialogTitle id='category-title'>
                    {category ? `Edit ${category.name}` : 'Add a category'}
                </DialogTitle>
                <DialogContent>
                    <Stack spacing={2.5} sx={{ pt: 1 }}>
                        <ApiErrorAlert error={generalError} />
                        <TextField
                            {...register('name')}
                            label='Name'
                            required
                            autoFocus
                            error={!!errors.name}
                            helperText={errors.name?.message}
                        />
                        <TextField
                            {...register('slug')}
                            label='Web address'
                            error={!!errors.slug}
                            helperText={
                                errors.slug?.message ??
                                (category
                                    ? 'Used in links like /events?category=… Changing it breaks links people saved.'
                                    : 'Leave empty to make one from the name.')
                            }
                        />
                        <TextField
                            {...register('description')}
                            label='Description (optional)'
                            multiline
                            minRows={2}
                            error={!!errors.description}
                            helperText={errors.description?.message}
                        />
                        <TextField
                            {...register('sortOrder', { valueAsNumber: true })}
                            label='Position'
                            type='number'
                            error={!!errors.sortOrder}
                            helperText={
                                errors.sortOrder?.message ?? 'Lower numbers are listed first.'
                            }
                            slotProps={{ htmlInput: { min: 0, max: 10000, step: 1 } }}
                            sx={{ maxWidth: 200 }}
                        />
                        <Controller
                            control={control}
                            name='isActive'
                            render={({ field }) => (
                                <FormControlLabel
                                    control={
                                        <Switch
                                            checked={field.value}
                                            onChange={(e) => field.onChange(e.target.checked)}
                                        />
                                    }
                                    label='Offered to visitors and organizers'
                                />
                            )}
                        />
                    </Stack>
                </DialogContent>
                <DialogActions>
                    <Button onClick={onClose} disabled={save.isPending}>
                        Cancel
                    </Button>
                    <Button type='submit' variant='contained' disabled={save.isPending}>
                        {save.isPending ? 'Saving…' : category ? 'Save changes' : 'Add category'}
                    </Button>
                </DialogActions>
            </Stack>
        </Dialog>
    );
};

export default CategoryDialog;
