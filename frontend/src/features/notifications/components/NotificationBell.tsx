import NotificationsNoneOutlined from '@mui/icons-material/NotificationsNoneOutlined';
import {
    Badge,
    Box,
    Button,
    CircularProgress,
    Divider,
    IconButton,
    Popover,
    Stack,
    Tooltip,
    Typography,
} from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { Link, useRouter } from '@tanstack/react-router';
import React, { useRef, useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useAuth } from '@/hooks/useAuth';
import { notificationKeys, notificationsApi } from '../api/notificationsApi';
import { useMarkRead, useUnreadCount } from '../hooks/useInbox';
import type { InboxItem } from '../types';
import { InboxList } from './InboxList';

const latest = 8;

/** The bell in the app bar: how many notifications are unread, and the latest ones at a click. */
export const NotificationBell: React.FC = () => {
    const { user } = useAuth();
    const router = useRouter();
    const [anchor, setAnchor] = useState<HTMLElement | null>(null);
    const [openedAt, setOpenedAt] = useState(0);
    const unread = useUnreadCount(user !== null);
    const recent = useQuery({
        queryKey: notificationKeys.list(1, false, latest),
        queryFn: () => notificationsApi.list(1, false, latest),
        enabled: anchor !== null,
    });
    const { markRead, markAllRead } = useMarkRead();
    const headingRef = useRef<HTMLHeadingElement | null>(null);

    if (!user) return null;

    const count = unread.data ?? 0;
    const label = count === 0 ? 'Notifications' : `Notifications, ${count} unread`;
    const close = () => setAnchor(null);
    const open = (item: InboxItem) => {
        if (item.readAtUtc === null) markRead.mutate(item.id);
        close();
        if (item.link) router.history.push(item.link);
    };
    const items = recent.data?.page.items ?? [];

    return (
        <>
            <Tooltip title='Notifications'>
                <IconButton
                    color='inherit'
                    aria-label={label}
                    aria-haspopup='dialog'
                    aria-expanded={anchor !== null}
                    onClick={(e) => {
                        setOpenedAt(Date.now());
                        setAnchor(e.currentTarget);
                    }}
                >
                    {/* No badge text at zero: a hidden "0" still counts as visible text for assistive tech. */}
                    <Badge badgeContent={count > 0 ? count : null} color='error' max={99}>
                        <NotificationsNoneOutlined />
                    </Badge>
                </IconButton>
            </Tooltip>
            <Popover
                open={anchor !== null}
                anchorEl={anchor}
                onClose={close}
                anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }}
                transformOrigin={{ vertical: 'top', horizontal: 'right' }}
                slotProps={{
                    paper: {
                        sx: { width: 'min(380px, calc(100vw - 32px))' },
                        role: 'dialog',
                        'aria-label': 'Notifications',
                    },
                }}
            >
                <Stack
                    direction='row'
                    alignItems='center'
                    justifyContent='space-between'
                    sx={{ px: 2, py: 1.25 }}
                >
                    <Typography
                        ref={headingRef}
                        tabIndex={-1}
                        variant='subtitle1'
                        component='h2'
                        sx={{ fontWeight: 700, '&:focus': { outline: 'none' } }}
                    >
                        Notifications
                    </Typography>
                    {count > 0 ? (
                        <Button
                            size='small'
                            onClick={() => {
                                // This button disappears once nothing is unread: move focus to the
                                // panel's heading first, so keyboard and screen-reader users keep their place.
                                headingRef.current?.focus();
                                markAllRead.mutate();
                            }}
                            disabled={markAllRead.isPending}
                        >
                            Mark all as read
                        </Button>
                    ) : null}
                </Stack>
                <Divider />
                <ApiErrorAlert error={recent.error} />
                {recent.isPending ? (
                    <Box sx={{ display: 'grid', placeItems: 'center', py: 4 }}>
                        <CircularProgress size={24} aria-label='Loading notifications' />
                    </Box>
                ) : items.length === 0 && recent.isSuccess ? (
                    <Typography color='text.secondary' sx={{ px: 2, py: 3 }}>
                        You are all caught up. News about your bookings and events shows up here.
                    </Typography>
                ) : (
                    <Box sx={{ maxHeight: 'min(60vh, 480px)', overflowY: 'auto' }}>
                        <InboxList items={items} onOpen={open} nowMs={openedAt} compact />
                    </Box>
                )}
                <Box sx={{ px: 2, py: 1.25 }}>
                    <Button component={Link} to='/notifications' onClick={close} size='small'>
                        See all notifications
                    </Button>
                </Box>
            </Popover>
        </>
    );
};

export default NotificationBell;
