import AdminPanelSettingsOutlined from '@mui/icons-material/AdminPanelSettingsOutlined';
import AccountCircleOutlined from '@mui/icons-material/AccountCircleOutlined';
import ConfirmationNumberOutlined from '@mui/icons-material/ConfirmationNumberOutlined';
import QrCode2Outlined from '@mui/icons-material/QrCode2Outlined';
import EventOutlined from '@mui/icons-material/EventOutlined';
import {
    Avatar,
    Box,
    Button,
    Divider,
    IconButton,
    ListItemIcon,
    Menu,
    MenuItem,
    Tooltip,
    Typography,
} from '@mui/material';
import Logout from '@mui/icons-material/Logout';
import { Link, useNavigate } from '@tanstack/react-router';
import React, { useState } from 'react';
import { useAuth } from '@/hooks/useAuth';
import { isAdmin } from '~features/admin/helpers/roles';

const initials = (name: string): string =>
    name
        .split(/\s+/)
        .filter(Boolean)
        .slice(0, 2)
        .map((part) => part[0]?.toUpperCase() ?? '')
        .join('') || '?';

/** Sign-in buttons for visitors; an account menu for signed-in users. */
export const UserMenu: React.FC = () => {
    const { user, logout } = useAuth();
    const navigate = useNavigate();
    const [anchor, setAnchor] = useState<HTMLElement | null>(null);

    if (!user) {
        return (
            <Box sx={{ display: 'flex', gap: 1 }}>
                <Button component={Link} to='/login' color='inherit'>
                    Sign in
                </Button>
                <Button
                    component={Link}
                    to='/register'
                    variant='contained'
                    sx={{ display: { xs: 'none', sm: 'inline-flex' } }}
                >
                    Create account
                </Button>
            </Box>
        );
    }

    const close = (): void => setAnchor(null);
    const signOut = async (): Promise<void> => {
        close();
        await logout();
        await navigate({ to: '/' });
    };

    return (
        <>
            <Tooltip title='Account'>
                <IconButton
                    onClick={(e) => setAnchor(e.currentTarget)}
                    aria-label={`Account menu for ${user.name}`}
                    aria-haspopup='menu'
                    aria-expanded={anchor ? 'true' : undefined}
                >
                    <Avatar sx={{ width: 32, height: 32, fontSize: 14, bgcolor: 'primary.main' }}>
                        {initials(user.name)}
                    </Avatar>
                </IconButton>
            </Tooltip>
            <Menu
                anchorEl={anchor}
                open={anchor !== null}
                onClose={close}
                anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }}
                transformOrigin={{ vertical: 'top', horizontal: 'right' }}
            >
                <Box sx={{ px: 2, py: 1, maxWidth: 260 }}>
                    <Typography fontWeight={600} noWrap>
                        {user.name}
                    </Typography>
                    <Typography variant='body2' color='text.secondary' noWrap>
                        {user.email}
                    </Typography>
                </Box>
                <Divider />
                <MenuItem component={Link} to='/bookings' onClick={close}>
                    <ListItemIcon>
                        <ConfirmationNumberOutlined fontSize='small' />
                    </ListItemIcon>
                    My bookings
                </MenuItem>
                <MenuItem component={Link} to='/tickets' onClick={close}>
                    <ListItemIcon>
                        <QrCode2Outlined fontSize='small' />
                    </ListItemIcon>
                    My tickets
                </MenuItem>
                <MenuItem component={Link} to='/organizer/events' onClick={close}>
                    <ListItemIcon>
                        <EventOutlined fontSize='small' />
                    </ListItemIcon>
                    My events
                </MenuItem>
                <MenuItem component={Link} to='/account' onClick={close}>
                    <ListItemIcon>
                        <AccountCircleOutlined fontSize='small' />
                    </ListItemIcon>
                    Your account
                </MenuItem>
                {isAdmin(user) ? (
                    <MenuItem component={Link} to='/admin/categories' onClick={close}>
                        <ListItemIcon>
                            <AdminPanelSettingsOutlined fontSize='small' />
                        </ListItemIcon>
                        Administration
                    </MenuItem>
                ) : null}
                <MenuItem onClick={() => void signOut()}>
                    <ListItemIcon>
                        <Logout fontSize='small' />
                    </ListItemIcon>
                    Sign out
                </MenuItem>
            </Menu>
        </>
    );
};

export default UserMenu;
