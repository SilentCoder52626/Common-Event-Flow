import { Alert, Box, Button, Stack, Typography } from '@mui/material';
import { useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import { TextLink } from '~components/TextLink/TextLink';
import React, { useState } from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { useAuth } from '@/hooks/useAuth';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { adminApi, adminKeys } from '../api/adminApi';
import { formatInstant } from '../helpers/format';
import { actionLabel, roleLooks, userStatusLooks } from '../helpers/labels';
import { roleOf } from '../helpers/roles';
import type { AdminUserDetail, PlatformRole, UserStatus } from '../types';
import { AdminPageHeader, BackLink, FactList, Section, StatusChip } from './AdminParts';
import { ReasonDialog } from './ReasonDialog';
import { RoleDialog } from './RoleDialog';

/** Why an account's status cannot be changed by this viewer, or null when it can. The server checks again. */
const lockedReason = (
    detail: AdminUserDetail,
    selfId: string | undefined,
    viewer: PlatformRole,
): string | null => {
    if (detail.user.id === selfId)
        return 'This is your own account; another administrator can change it.';
    if (detail.user.role === 'SuperAdmin')
        return "Super administrators are managed by the platform's operators, not here.";
    if (detail.user.role === 'Admin' && viewer !== 'SuperAdmin')
        return 'Only a super administrator can suspend or reinstate an administrator.';
    if (detail.user.status === 'Deactivated')
        return 'The owner closed this account; it stays as they left it.';
    return null;
};

/** One line of the account's history, in plain words. */
const historyTitle = (action: string, role: PlatformRole | null): string =>
    action === 'user.role_changed' && role
        ? `Role changed to ${roleLooks[role].label.toLowerCase()}`
        : actionLabel(action);

const UserDetail: React.FC<{ userId: string }> = ({ userId }) => {
    const { user: me } = useAuth();
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const { data } = useSuspenseQuery({
        queryKey: adminKeys.user(userId),
        queryFn: () => adminApi.getUser(userId),
    });
    const [changing, setChanging] = useState<UserStatus | null>(null);
    const [changingRole, setChangingRole] = useState(false);
    const { user } = data;
    const viewer = roleOf(me);
    const locked = lockedReason(data, me?.id, viewer);
    const canChangeRole =
        viewer === 'SuperAdmin' &&
        user.id !== me?.id &&
        user.role !== 'SuperAdmin' &&
        user.status !== 'Deactivated';
    const next: UserStatus = user.status === 'Suspended' ? 'Active' : 'Suspended';

    return (
        <Stack spacing={4}>
            <AdminPageHeader
                back={<BackLink to='/admin/users'>All accounts</BackLink>}
                title={user.name}
                actions={
                    locked ? null : next === 'Suspended' ? (
                        <Button variant='outlined' color='error' onClick={() => setChanging(next)}>
                            Suspend account
                        </Button>
                    ) : (
                        <Button variant='contained' onClick={() => setChanging(next)}>
                            Reinstate account
                        </Button>
                    )
                }
            />
            {locked ? <Alert severity='info'>{locked}</Alert> : null}
            {user.status === 'Suspended' ? (
                <Alert severity='warning'>
                    Suspended: this person cannot sign in, book or organize until reinstated.
                </Alert>
            ) : null}
            <FactList
                facts={[
                    ['Email', `${user.email}${user.emailConfirmed ? '' : ' (not verified)'}`],
                    ['Status', <StatusChip key='s' look={userStatusLooks[user.status]} />],
                    [
                        'Role',
                        <Stack key='r' direction='row' spacing={1} alignItems='center'>
                            <StatusChip look={roleLooks[user.role]} />
                            {canChangeRole ? (
                                <Button size='small' onClick={() => setChangingRole(true)}>
                                    Change role
                                </Button>
                            ) : null}
                        </Stack>,
                    ],
                    ['Joined', formatInstant(user.createdAtUtc)],
                    [
                        'Last active',
                        data.lastActiveAtUtc
                            ? formatInstant(data.lastActiveAtUtc)
                            : 'Never signed in',
                    ],
                    [
                        'Signed in on',
                        data.activeSessions === 1 ? '1 device' : `${data.activeSessions} devices`,
                    ],
                    [
                        'Bookings',
                        data.bookings > 0 ? (
                            <TextLink key='b' to='/admin/bookings' search={{ q: user.email }}>
                                {data.bookings === 1 ? '1 booking' : `${data.bookings} bookings`}
                            </TextLink>
                        ) : (
                            'None'
                        ),
                    ],
                    [
                        'Events organized',
                        data.eventsOrganized > 0 ? (
                            <TextLink key='e' to='/admin/events' search={{ q: user.email }}>
                                {data.eventsOrganized === 1
                                    ? '1 event'
                                    : `${data.eventsOrganized} events`}
                            </TextLink>
                        ) : (
                            'None'
                        ),
                    ],
                ]}
            />
            <Section
                title='Account history'
                actions={
                    <TextLink to='/admin/audit-log' search={{ actor: user.id }} variant='body2'>
                        Their actions in the audit log
                    </TextLink>
                }
            >
                {data.statusHistory.length === 0 ? (
                    <Typography color='text.secondary'>
                        No administrator has changed this account's role or status.
                    </Typography>
                ) : (
                    <Stack component='ol' spacing={2} sx={{ m: 0, pl: 0, listStyle: 'none' }}>
                        {data.statusHistory.map((h) => (
                            <Box
                                component='li'
                                key={`${h.atUtc}-${h.action}`}
                                sx={{ borderLeft: 2, borderColor: 'divider', pl: 2 }}
                            >
                                <Typography sx={{ fontWeight: 600 }}>
                                    {historyTitle(h.action, h.role)}
                                </Typography>
                                <Typography variant='body2' color='text.secondary'>
                                    {formatInstant(h.atUtc)}
                                    {h.byName ? ` by ${h.byName}` : ''}
                                </Typography>
                                {h.reason ? (
                                    <Typography sx={{ mt: 0.5 }}>{h.reason}</Typography>
                                ) : null}
                            </Box>
                        ))}
                    </Stack>
                )}
            </Section>
            {changingRole ? (
                <RoleDialog user={user} onClose={() => setChangingRole(false)} />
            ) : null}
            {changing ? (
                <ReasonDialog
                    title={
                        changing === 'Suspended'
                            ? `Suspend ${user.name}?`
                            : `Reinstate ${user.name}?`
                    }
                    consequence={
                        changing === 'Suspended'
                            ? 'They are signed out everywhere at once and cannot sign in, book or organize until reinstated. Their bookings and tickets stay as they are.'
                            : 'They can sign in again straight away.'
                    }
                    destructive={changing === 'Suspended'}
                    confirmLabel={
                        changing === 'Suspended' ? 'Suspend account' : 'Reinstate account'
                    }
                    pendingLabel={changing === 'Suspended' ? 'Suspending…' : 'Reinstating…'}
                    submit={(reason) => adminApi.setUserStatus(user.id, changing, reason)}
                    onDone={(updated) => {
                        queryClient.setQueryData(adminKeys.user(user.id), updated);
                        void queryClient.invalidateQueries({ queryKey: adminKeys.userLists });
                        void queryClient.invalidateQueries({ queryKey: adminKeys.auditAll });
                        showSuccess(
                            changing === 'Suspended'
                                ? `${user.name} is suspended.`
                                : `${user.name} is reinstated.`,
                        );
                        setChanging(null);
                    }}
                    onClose={() => setChanging(null)}
                />
            ) : null}
        </Stack>
    );
};

/** One account: what it has done, its standing, and suspending or reinstating it. */
export const UserDetailPage: React.FC<{ userId: string }> = ({ userId }) => (
    <QueryErrorBoundary fallbackTitle='Could not load this account.'>
        <SuspenseLoader minHeight={320} label='Loading the account'>
            <UserDetail userId={userId} />
        </SuspenseLoader>
    </QueryErrorBoundary>
);

export default UserDetailPage;
