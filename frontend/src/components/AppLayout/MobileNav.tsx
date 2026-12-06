import CloseRounded from '@mui/icons-material/CloseRounded';
import DarkModeOutlined from '@mui/icons-material/DarkModeOutlined';
import LightModeOutlined from '@mui/icons-material/LightModeOutlined';
import MenuRounded from '@mui/icons-material/MenuRounded';
import {
    Box,
    Button,
    Divider,
    Drawer,
    IconButton,
    List,
    ListItemButton,
    type ListItemButtonProps,
    ListItemText,
    ListSubheader,
    Stack,
} from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import { useColorScheme } from '@mui/material/styles';
import { createLink, Link } from '@tanstack/react-router';
import React, { useCallback, useId, useState } from 'react';
import { useAuth } from '@/hooks/useAuth';
import { isAdmin } from '~features/admin/helpers/roles';
import { TicketGlyph } from './BrandMark';
import { accountGroup, discoverGroup, memberGroups, type NavGroup } from './navigation';

/** A list row that is a real router link (typed `to` and `search`, middle-click works). */
const ListItemLink = createLink(
    React.forwardRef<HTMLAnchorElement, ListItemButtonProps<'a'>>((props, ref) => (
        <ListItemButton component='a' ref={ref} {...props} />
    )),
);

const styles: Record<string, SxProps<Theme>> = {
    paper: { width: 'min(340px, 88vw)', display: 'flex', flexDirection: 'column' },
    head: {
        px: 2,
        py: 1.5,
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'space-between',
    },
    subheader: {
        bgcolor: 'transparent',
        color: 'text.secondary',
        fontWeight: 600,
        fontSize: '0.8125rem',
        lineHeight: 2.5,
        px: 3, // in line with the item text
    },
    item: {
        mx: 1,
        minHeight: 48,
        '&[aria-current="page"]': { bgcolor: 'action.selected' },
        '&[aria-current="page"] .MuiListItemText-primary': { fontWeight: 600 },
    },
};

const Group: React.FC<{ group: NavGroup; onNavigate: () => void }> = ({ group, onNavigate }) => {
    const headingId = useId();
    return (
        <List
            dense
            aria-labelledby={headingId}
            subheader={
                <ListSubheader id={headingId} disableSticky sx={styles.subheader}>
                    {group.name}
                </ListSubheader>
            }
        >
            {group.items.map((item) => (
                <ListItemLink
                    key={item.label}
                    {...item.link}
                    activeProps={{ 'aria-current': 'page' }}
                    activeOptions={{ includeSearch: item.link.search !== undefined }}
                    onClick={onNavigate}
                    sx={styles.item}
                >
                    <ListItemText primary={item.label} />
                </ListItemLink>
            ))}
        </List>
    );
};

/**
 * Phones only: a menu button opening every destination in a side sheet, with the colour mode
 * switch (the bar has no room for it) and, for visitors, the sign-in actions.
 */
export const MobileNav: React.FC = () => {
    const { user } = useAuth();
    const [open, setOpen] = useState(false);
    const drawerId = useId();
    const { mode, systemMode, setMode } = useColorScheme();
    const dark = (mode === 'system' ? systemMode : mode) === 'dark';
    const close = useCallback(() => setOpen(false), []);

    const groups = user
        ? [discoverGroup, ...memberGroups, accountGroup(isAdmin(user))]
        : [discoverGroup];

    return (
        <Box sx={{ display: { xs: 'flex', sm: 'none' } }}>
            <IconButton
                edge='end'
                aria-label='Open menu'
                aria-haspopup='dialog'
                aria-expanded={open}
                aria-controls={open ? drawerId : undefined}
                onClick={() => setOpen(true)}
            >
                <MenuRounded />
            </IconButton>
            <Drawer
                anchor='right'
                open={open}
                onClose={close}
                slotProps={{
                    paper: {
                        id: drawerId,
                        role: 'dialog',
                        'aria-modal': true,
                        'aria-label': 'Menu',
                        sx: styles.paper,
                    },
                }}
            >
                <Box sx={styles.head}>
                    <TicketGlyph size={24} />
                    <IconButton aria-label='Close menu' onClick={close}>
                        <CloseRounded />
                    </IconButton>
                </Box>
                <Divider />
                <Box component='nav' aria-label='Site' sx={{ flex: 1, overflowY: 'auto', pb: 1 }}>
                    {groups.map((g) => (
                        <Group key={g.name} group={g} onNavigate={close} />
                    ))}
                </Box>
                <Divider />
                <Stack spacing={1} sx={{ p: 2 }}>
                    <Button
                        variant='outlined'
                        startIcon={dark ? <LightModeOutlined /> : <DarkModeOutlined />}
                        onClick={() => setMode(dark ? 'light' : 'dark')}
                    >
                        {dark ? 'Use light mode' : 'Use dark mode'}
                    </Button>
                    {user ? null : (
                        <>
                            <Button
                                component={Link}
                                to='/register'
                                variant='contained'
                                onClick={close}
                            >
                                Create account
                            </Button>
                            <Button component={Link} to='/login' variant='text' onClick={close}>
                                Sign in
                            </Button>
                        </>
                    )}
                </Stack>
            </Drawer>
        </Box>
    );
};

export default MobileNav;
