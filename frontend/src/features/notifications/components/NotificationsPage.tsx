import NotificationsNoneOutlined from '@mui/icons-material/NotificationsNoneOutlined';
import { Button, Pagination, Paper, Stack, Tab, Tabs, Typography } from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { useNavigate, useRouter } from '@tanstack/react-router';
import React, { useState } from 'react';
import { EmptyState } from '~components/EmptyState/EmptyState';
import { PageHeader } from '~components/PageHeader/PageHeader';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { notificationKeys, notificationsApi } from '../api/notificationsApi';
import { useMarkRead } from '../hooks/useInbox';
import type { InboxItem } from '../types';
import { InboxList } from './InboxList';

const pageSize = 20;

const InboxView: React.FC<{ page: number; unreadOnly: boolean }> = ({ page, unreadOnly }) => {
    const navigate = useNavigate();
    const router = useRouter();
    const [nowMs] = useState(() => Date.now());
    const { data } = useSuspenseQuery({
        queryKey: notificationKeys.list(page, unreadOnly, pageSize),
        queryFn: () => notificationsApi.list(page, unreadOnly, pageSize),
    });
    const { markRead, markAllRead } = useMarkRead();
    const open = (item: InboxItem) => {
        if (item.readAtUtc === null) markRead.mutate(item.id);
        if (item.link) router.history.push(item.link);
    };

    return (
        <Stack spacing={2}>
            <Stack
                direction='row'
                alignItems='center'
                justifyContent='space-between'
                flexWrap='wrap'
                useFlexGap
                spacing={1}
            >
                <Typography color='text.secondary' role='status'>
                    {data.unreadCount === 0 ? 'Nothing unread.' : `${data.unreadCount} unread`}
                </Typography>
                {data.unreadCount > 0 ? (
                    <Button
                        variant='outlined'
                        size='small'
                        onClick={() => markAllRead.mutate()}
                        disabled={markAllRead.isPending}
                    >
                        Mark all as read
                    </Button>
                ) : null}
            </Stack>
            {data.page.totalCount === 0 ? (
                <EmptyState
                    icon={<NotificationsNoneOutlined />}
                    title={unreadOnly ? 'No unread notifications' : 'No notifications yet'}
                    description='Bookings, payments and changes to events you are going to show up here.'
                />
            ) : (
                <Paper variant='outlined' sx={{ overflow: 'hidden' }}>
                    <InboxList items={data.page.items} onOpen={open} nowMs={nowMs} />
                </Paper>
            )}
            {data.page.totalPages > 1 ? (
                <Pagination
                    page={data.page.page}
                    count={data.page.totalPages}
                    onChange={(_, next) =>
                        void navigate({
                            to: '/notifications',
                            search: (s) => ({ ...s, page: next > 1 ? next : undefined }),
                        })
                    }
                    sx={{ alignSelf: 'center' }}
                />
            ) : null}
        </Stack>
    );
};

/** My notifications (FR-NTF-08): everything the bell has shown, with read and unread. */
export const NotificationsPage: React.FC<{ page: number; unreadOnly: boolean }> = ({
    page,
    unreadOnly,
}) => {
    const navigate = useNavigate();
    return (
        <Stack spacing={3} sx={{ maxWidth: 760 }}>
            <PageHeader
                title='Notifications'
                description='Updates about your bookings, payments and the events you are going to.'
                sx={{ mb: 0 }}
            />
            <Tabs
                value={unreadOnly ? 'unread' : 'all'}
                onChange={(_, next: string) =>
                    void navigate({
                        to: '/notifications',
                        search: next === 'unread' ? { unread: true } : {},
                        replace: true,
                    })
                }
                aria-label='Show'
                sx={{ borderBottom: 1, borderColor: 'divider' }}
            >
                <Tab value='all' label='All' />
                <Tab value='unread' label='Unread' />
            </Tabs>
            <QueryErrorBoundary fallbackTitle='Could not load your notifications.'>
                <SuspenseLoader minHeight={240} label='Loading notifications'>
                    <InboxView page={page} unreadOnly={unreadOnly} />
                </SuspenseLoader>
            </QueryErrorBoundary>
        </Stack>
    );
};

export default NotificationsPage;
