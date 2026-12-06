import { Box, Button } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import { Link } from '@tanstack/react-router';
import React from 'react';
import { useAuth } from '@/hooks/useAuth';

const linkSx: SxProps<Theme> = {
    color: 'text.secondary',
    fontWeight: 500,
    paddingInline: 1.75,
    '&:hover': { color: 'text.primary', bgcolor: 'action.hover' },
    '&[aria-current="page"]': {
        color: 'text.primary',
        fontWeight: 600,
        bgcolor: 'action.selected',
    },
};

/**
 * The bar's navigation from tablet width up; organizer links appear once signed in (anyone can
 * organize events). Phones get the same destinations from the menu button instead.
 */
export const MainNav: React.FC = () => {
    const { user } = useAuth();
    return (
        <Box
            component='nav'
            aria-label='Main'
            sx={{ display: { xs: 'none', sm: 'flex' }, gap: 0.5, ml: { sm: 2, md: 4 } }}
        >
            <Button
                component={Link}
                to='/events'
                activeProps={{ 'aria-current': 'page' }}
                activeOptions={{ includeSearch: false }}
                sx={linkSx}
            >
                Explore
            </Button>
            {user ? (
                <Button
                    component={Link}
                    to='/organizer/events'
                    activeProps={{ 'aria-current': 'page' }}
                    sx={linkSx}
                >
                    My events
                </Button>
            ) : null}
        </Box>
    );
};

export default MainNav;
