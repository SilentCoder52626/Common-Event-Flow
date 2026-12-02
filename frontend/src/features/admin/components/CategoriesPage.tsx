import AddOutlined from '@mui/icons-material/AddOutlined';
import {
    Box,
    Button,
    Chip,
    Stack,
    Table,
    TableBody,
    TableCell,
    TableContainer,
    TableHead,
    TableRow,
    Typography,
} from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import React, { useState } from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { visuallyHidden } from '@/lib/a11y';
import { adminApi, adminKeys } from '../api/adminApi';
import type { AdminCategory } from '../types';
import { CategoryDialog } from './CategoryDialog';

/** Where the dialog is: closed, adding, or editing one category. */
type Editing = { open: false } | { open: true; category: AdminCategory | null };

const CategoryTable: React.FC = () => {
    const { data: categories } = useSuspenseQuery({
        queryKey: adminKeys.categories,
        queryFn: adminApi.listCategories,
    });
    const nextSortOrder = Math.max(0, ...categories.map((c) => c.sortOrder)) + 10;
    const [editing, setEditing] = useState<Editing>({ open: false });
    const open = (category: AdminCategory | null): void => setEditing({ open: true, category });

    return (
        <Stack spacing={2}>
            <Stack direction='row' justifyContent='space-between' alignItems='center' spacing={2}>
                <Typography color='text.secondary' role='status'>
                    {categories.length === 1 ? '1 category' : `${categories.length} categories`},{' '}
                    {categories.filter((c) => !c.isActive).length} hidden
                </Typography>
                <Button variant='contained' startIcon={<AddOutlined />} onClick={() => open(null)}>
                    Add category
                </Button>
            </Stack>
            {categories.length === 0 ? (
                <Typography color='text.secondary' sx={{ py: 4 }}>
                    No categories yet. Add one so organizers can file their events under it.
                </Typography>
            ) : (
                <TableContainer
                    sx={{ border: 1, borderColor: 'divider', borderRadius: 2, overflowX: 'auto' }}
                >
                    <Table aria-label='Categories' sx={{ minWidth: 560 }}>
                        <TableHead>
                            <TableRow>
                                <TableCell>Name</TableCell>
                                <TableCell>Web address</TableCell>
                                <TableCell align='right'>Position</TableCell>
                                <TableCell>Status</TableCell>
                                <TableCell>
                                    <Box component='span' sx={visuallyHidden}>
                                        Actions
                                    </Box>
                                </TableCell>
                            </TableRow>
                        </TableHead>
                        <TableBody>
                            {categories.map((c) => (
                                <TableRow key={c.id} hover>
                                    <TableCell sx={{ maxWidth: 320 }}>
                                        <Typography fontWeight={600}>{c.name}</Typography>
                                        {c.description ? (
                                            <Typography variant='body2' color='text.secondary'>
                                                {c.description}
                                            </Typography>
                                        ) : null}
                                    </TableCell>
                                    <TableCell sx={{ color: 'text.secondary' }}>{c.slug}</TableCell>
                                    <TableCell
                                        align='right'
                                        sx={{ fontVariantNumeric: 'tabular-nums' }}
                                    >
                                        {c.sortOrder}
                                    </TableCell>
                                    <TableCell>
                                        {c.isActive ? (
                                            <Chip label='Offered' color='success' size='small' />
                                        ) : (
                                            <Chip label='Hidden' size='small' variant='outlined' />
                                        )}
                                    </TableCell>
                                    <TableCell align='right'>
                                        <Button
                                            size='small'
                                            onClick={() => open(c)}
                                            aria-label={`Edit ${c.name}`}
                                        >
                                            Edit
                                        </Button>
                                    </TableCell>
                                </TableRow>
                            ))}
                        </TableBody>
                    </Table>
                </TableContainer>
            )}
            {editing.open ? (
                <CategoryDialog
                    category={editing.category}
                    nextSortOrder={nextSortOrder}
                    onClose={() => setEditing({ open: false })}
                />
            ) : null}
        </Stack>
    );
};

/** Administrators manage event categories (FR-ADM-04). */
export const CategoriesPage: React.FC = () => (
    <Stack spacing={3} sx={{ maxWidth: 960 }}>
        <Stack spacing={1}>
            <Typography variant='h1'>Categories</Typography>
            <Typography color='text.secondary' sx={{ maxWidth: 640 }}>
                What visitors browse by and organizers file events under. Categories are never
                deleted: hide one and events already in it keep it.
            </Typography>
        </Stack>
        <QueryErrorBoundary fallbackTitle='Could not load the categories.'>
            <SuspenseLoader minHeight={240} label='Loading categories'>
                <CategoryTable />
            </SuspenseLoader>
        </QueryErrorBoundary>
    </Stack>
);

export default CategoriesPage;
