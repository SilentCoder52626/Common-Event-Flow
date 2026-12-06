import { AppBar, Box, Container, Link as MuiLink, Toolbar } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import React from 'react';
import { useTitleFromHeading } from '@/hooks/useTitleFromHeading';
import { NotificationBell } from '~features/notifications/components/NotificationBell';
import { BrandMark } from './BrandMark';
import { ColorModeToggle } from './ColorModeToggle';
import { MainNav } from './MainNav';
import { MobileNav } from './MobileNav';
import { SiteFooter } from './SiteFooter';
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
        color: 'text.primary',
        borderRadius: 1,
        displayPrint: 'none',
        '&:focus': { top: 8, boxShadow: 3 }, // shadowed only once shown: off-screen it would bleed in
    },
    // A translucent material over the page; solid wherever translucency is unsupported or unwanted.
    bar: (theme) => ({
        borderBottom: 1,
        borderColor: 'divider',
        color: 'text.primary',
        backgroundColor: 'rgba(247, 245, 240, 0.82)',
        backdropFilter: 'saturate(180%) blur(16px)',
        WebkitBackdropFilter: 'saturate(180%) blur(16px)',
        displayPrint: 'none',
        ...theme.applyStyles('dark', { backgroundColor: 'rgba(18, 17, 21, 0.8)' }),
        '@media (prefers-reduced-transparency: reduce)': {
            backgroundColor: theme.vars?.palette.background.default,
            backdropFilter: 'none',
        },
        '@supports not ((backdrop-filter: blur(1px)) or (-webkit-backdrop-filter: blur(1px)))': {
            backgroundColor: theme.vars?.palette.background.default,
        },
    }),
    toolbar: { minHeight: { xs: 60, sm: 68 }, gap: { xs: 0.5, sm: 1 } },
    main: {
        flex: 1,
        width: '100%',
        py: { xs: 3, sm: 4, md: 6 },
        '@media print': { py: 0 },
    },
};

/** Page frame shared by every route: skip link, app bar, main landmark and footer. */
export const AppLayout: React.FC<{ children: React.ReactNode }> = ({ children }) => {
    useTitleFromHeading('main-content');
    return (
        <Box sx={{ display: 'flex', flexDirection: 'column', minHeight: '100dvh' }}>
            <MuiLink href='#main-content' sx={styles.skipLink}>
                Skip to main content
            </MuiLink>

            <AppBar position='sticky' color='transparent' elevation={0} sx={styles.bar}>
                <Container maxWidth='lg'>
                    <Toolbar disableGutters sx={styles.toolbar}>
                        <BrandMark />
                        <MainNav />
                        <Box sx={{ flex: 1 }} />
                        <NotificationBell />
                        <Box sx={{ display: { xs: 'none', sm: 'flex' } }}>
                            <ColorModeToggle />
                        </Box>
                        <UserMenu />
                        <MobileNav />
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

            <SiteFooter />
        </Box>
    );
};

export default AppLayout;
