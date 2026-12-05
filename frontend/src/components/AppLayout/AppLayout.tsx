import { AppBar, Box, Container, Link as MuiLink, Toolbar, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import { Link } from '@tanstack/react-router';
import React from 'react';
import { useTitleFromHeading } from '@/hooks/useTitleFromHeading';
import { NotificationBell } from '~features/notifications/components/NotificationBell';
import { ColorModeToggle } from './ColorModeToggle';
import { MainNav } from './MainNav';
import { UserMenu } from './UserMenu';

const styles: Record<string, SxProps<Theme>> = {
    skipLink: {
        position: 'absolute',
        left: 8,
        top: -48,
        zIndex: (theme) => theme.zIndex.tooltip,
        px: 2,
        py: 1,
        bgcolor: 'background.paper',
        borderRadius: 1,
        '&:focus': { top: 8 },
    },
    brand: {
        color: 'inherit',
        textDecoration: 'none',
        fontWeight: 700,
        letterSpacing: '-0.01em',
        fontSize: { xs: '1.05rem', sm: '1.25rem' }, // the whole bar fits a 360px phone
        whiteSpace: 'nowrap',
    },
    main: { flex: 1, py: { xs: 3, md: 5 }, '@media print': { py: 0 } },
    // Printed pages (a ticket) carry only their content.
    footer: {
        py: 3,
        borderTop: 1,
        borderColor: 'divider',
        color: 'text.secondary',
        displayPrint: 'none',
    },
};

/** Page frame shared by every route: skip link, app bar, main landmark and footer. */
export const AppLayout: React.FC<{ children: React.ReactNode }> = ({ children }) => {
    useTitleFromHeading('main-content');
    return (
        <Box sx={{ display: 'flex', flexDirection: 'column', minHeight: '100vh' }}>
            <MuiLink
                href='#main-content'
                sx={[styles.skipLink, { displayPrint: 'none' }] as SxProps<Theme>}
            >
                Skip to main content
            </MuiLink>

            <AppBar
                position='sticky'
                color='default'
                elevation={0}
                sx={{ borderBottom: 1, borderColor: 'divider', displayPrint: 'none' }}
            >
                <Container maxWidth='lg'>
                    <Toolbar disableGutters sx={{ gap: { xs: 0.5, sm: 2 } }}>
                        <Typography variant='h6' component={Link} to='/' sx={styles.brand}>
                            CommonEventFlow
                        </Typography>
                        <MainNav />
                        <NotificationBell />
                        {/* On phones the bar is too narrow for it; signed-in users find it in their menu. */}
                        <Box sx={{ display: { xs: 'none', sm: 'flex' } }}>
                            <ColorModeToggle />
                        </Box>
                        <UserMenu />
                    </Toolbar>
                </Container>
            </AppBar>

            <Container
                component='main'
                id='main-content'
                tabIndex={-1}
                maxWidth='lg'
                sx={styles.main}
            >
                {children}
            </Container>

            <Box component='footer' sx={styles.footer}>
                <Container maxWidth='lg'>
                    <Typography variant='body2'>
                        © {new Date().getFullYear()} CommonEventFlow
                    </Typography>
                </Container>
            </Box>
        </Box>
    );
};

export default AppLayout;
