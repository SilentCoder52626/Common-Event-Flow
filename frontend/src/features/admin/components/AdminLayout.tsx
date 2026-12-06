import { Box, Stack, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import { Outlet } from '@tanstack/react-router';
import { TextLink } from '~components/TextLink/TextLink';
import React from 'react';

/** The admin pages, grouped by the job they serve. */
const groups = [
    { name: 'Needs attention', links: [{ to: '/admin/attention', label: 'Payments and refunds' }] },
    {
        name: 'People and events',
        links: [
            { to: '/admin/users', label: 'Accounts' },
            { to: '/admin/events', label: 'Events' },
        ],
    },
    {
        name: 'Money',
        links: [
            { to: '/admin/bookings', label: 'Bookings' },
            { to: '/admin/payments', label: 'Payments' },
        ],
    },
    {
        name: 'Platform',
        links: [
            { to: '/admin/categories', label: 'Categories' },
            { to: '/admin/settings', label: 'Settings' },
            { to: '/admin/audit-log', label: 'Audit log' },
        ],
    },
] as const;

const linkSx: SxProps<Theme> = {
    display: 'block',
    px: 1.5,
    py: { xs: 1, md: 0.875 },
    borderRadius: 1,
    color: 'text.secondary',
    fontSize: '0.9375rem',
    fontWeight: 500,
    textDecoration: 'none',
    whiteSpace: 'nowrap',
    '&:hover': { bgcolor: 'action.hover', color: 'text.primary' },
    '&[aria-current="page"]': {
        bgcolor: 'action.selected',
        color: 'text.primary',
        fontWeight: 600,
        boxShadow: (theme) => `inset 2px 0 0 ${theme.vars?.palette.secondary.main}`,
    },
};

/**
 * The admin frame: a rail of every admin page beside the page itself. On narrow screens the rail
 * becomes one scrolling row above the page.
 */
export const AdminLayout: React.FC = () => (
    <Box
        sx={{
            display: 'grid',
            gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: '200px minmax(0, 1fr)' },
            gap: { xs: 2, md: 5 },
            alignItems: 'start',
        }}
    >
        <Box
            component='nav'
            aria-label='Administration'
            sx={{
                position: { md: 'sticky' },
                top: { md: 88 },
                overflowX: { xs: 'auto', md: 'visible' },
                mx: { xs: -2, sm: 0 },
                px: { xs: 2, sm: 0 },
                pb: { xs: 1, md: 0 },
                borderBottom: { xs: 1, md: 0 },
                borderColor: 'divider',
            }}
        >
            <Stack direction={{ xs: 'row', md: 'column' }} spacing={{ xs: 1, md: 2.5 }}>
                {groups.map((group) => (
                    <Stack
                        key={group.name}
                        component='section'
                        aria-label={group.name}
                        direction={{ xs: 'row', md: 'column' }}
                        spacing={0.25}
                    >
                        <Typography
                            variant='caption'
                            sx={{
                                display: { xs: 'none', md: 'block' },
                                px: 1.5,
                                pb: 0.5,
                                fontWeight: 600,
                                color: 'text.primary',
                            }}
                        >
                            {group.name}
                        </Typography>
                        {group.links.map((link) => (
                            <TextLink
                                key={link.to}
                                to={link.to}
                                activeProps={{ 'aria-current': 'page' }}
                                activeOptions={{ includeSearch: false }}
                                sx={linkSx}
                            >
                                {link.label}
                            </TextLink>
                        ))}
                    </Stack>
                ))}
            </Stack>
        </Box>
        <Box sx={{ minWidth: 0 }}>
            <Outlet />
        </Box>
    </Box>
);

export default AdminLayout;
