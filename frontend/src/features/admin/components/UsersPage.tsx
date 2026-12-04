import {
    MenuItem,
    Stack,
    Table,
    TableBody,
    TableCell,
    TableHead,
    TableRow,
    TextField,
    Typography,
} from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { TextLink } from '~components/TextLink/TextLink';
import React, { useState } from 'react';
import { adminApi, adminKeys } from '../api/adminApi';
import { counted, formatInstant } from '../helpers/format';
import { platformRoles, roleLooks, userStatuses, userStatusLooks } from '../helpers/labels';
import type { PlatformRole, UserQuery, UserStatus } from '../types';
import { AdminPageHeader, FilterBar, ListFrame, StatusChip } from './AdminParts';

interface UsersPageProps {
    query: UserQuery;
    page: number;
    onNavigate: (query: UserQuery, page: number) => void;
}

/** Every account, to find a person and act on their account (FR-ADM-01). */
export const UsersPage: React.FC<UsersPageProps> = ({ query, page, onNavigate }) => {
    const [text, setText] = useState(query.search ?? '');
    const list = useQuery({
        queryKey: adminKeys.users(query, page),
        queryFn: () => adminApi.listUsers(query, page),
        placeholderData: keepPreviousData,
    });
    const filtered = !!query.search || !!query.status || !!query.role;

    return (
        <Stack spacing={3}>
            <AdminPageHeader
                title='Accounts'
                description='Everyone who has signed up. Open an account to see its activity, or to suspend it.'
            />
            <FilterBar
                label='Name or email'
                text={text}
                onText={setText}
                onSubmit={() => onNavigate({ ...query, search: text.trim() || undefined }, 1)}
                onClear={
                    filtered
                        ? () => {
                              setText('');
                              onNavigate({}, 1);
                          }
                        : undefined
                }
            >
                <TextField
                    select
                    size='small'
                    label='Status'
                    value={query.status ?? ''}
                    onChange={(e) =>
                        onNavigate(
                            {
                                ...query,
                                status: (e.target.value || undefined) as UserStatus | undefined,
                            },
                            1,
                        )
                    }
                    sx={{ minWidth: 160 }}
                >
                    <MenuItem value=''>Any status</MenuItem>
                    {userStatuses.map((s) => (
                        <MenuItem key={s} value={s}>
                            {userStatusLooks[s].label}
                        </MenuItem>
                    ))}
                </TextField>
                <TextField
                    select
                    size='small'
                    label='Role'
                    value={query.role ?? ''}
                    onChange={(e) =>
                        onNavigate(
                            {
                                ...query,
                                role: (e.target.value || undefined) as PlatformRole | undefined,
                            },
                            1,
                        )
                    }
                    sx={{ minWidth: 190 }}
                >
                    <MenuItem value=''>Any role</MenuItem>
                    {platformRoles.map((r) => (
                        <MenuItem key={r} value={r}>
                            {roleLooks[r].label}
                        </MenuItem>
                    ))}
                </TextField>
            </FilterBar>
            <ListFrame
                query={list}
                count={counted('account', 'accounts')}
                noMatch='No account matches these filters.'
                empty='No accounts yet.'
                filtered={filtered}
                onPage={(next) => onNavigate(query, next)}
            >
                {(users) => (
                    <Table aria-label='Accounts' sx={{ minWidth: 640 }}>
                        <TableHead>
                            <TableRow>
                                <TableCell>Account</TableCell>
                                <TableCell>Status</TableCell>
                                <TableCell>Role</TableCell>
                                <TableCell>Joined</TableCell>
                            </TableRow>
                        </TableHead>
                        <TableBody>
                            {users.map((u) => (
                                <TableRow key={u.id} hover>
                                    <TableCell>
                                        <TextLink
                                            to='/admin/users/$userId'
                                            params={{ userId: u.id }}
                                            sx={{ fontWeight: 600 }}
                                        >
                                            {u.name}
                                        </TextLink>
                                        <Typography
                                            variant='body2'
                                            color='text.secondary'
                                            sx={{ overflowWrap: 'anywhere' }}
                                        >
                                            {u.email}
                                            {u.emailConfirmed ? '' : ' (not verified)'}
                                        </Typography>
                                    </TableCell>
                                    <TableCell>
                                        <StatusChip look={userStatusLooks[u.status]} />
                                    </TableCell>
                                    <TableCell>
                                        <StatusChip look={roleLooks[u.role]} />
                                    </TableCell>
                                    <TableCell sx={{ whiteSpace: 'nowrap' }}>
                                        {formatInstant(u.createdAtUtc)}
                                    </TableCell>
                                </TableRow>
                            ))}
                        </TableBody>
                    </Table>
                )}
            </ListFrame>
        </Stack>
    );
};

export default UsersPage;
