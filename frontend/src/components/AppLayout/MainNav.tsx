import { Box, Button } from '@mui/material';
import { Link } from '@tanstack/react-router';
import React from 'react';
import { useAuth } from '@/hooks/useAuth';

/** Main navigation; organizer links appear once signed in (anyone can organize events). */
export const MainNav: React.FC = () => {
    const { user } = useAuth();
    return (
        <Box component='nav' aria-label='Main' sx={{ flex: 1, display: 'flex', gap: 1 }}>
            <Button
                component={Link}
                to='/events'
                color='inherit'
                activeProps={{ 'aria-current': 'page' }}
                activeOptions={{ includeSearch: false }}
            >
                Explore
            </Button>
            {user ? (
                <Button
                    component={Link}
                    to='/organizer/events'
                    color='inherit'
                    activeProps={{ 'aria-current': 'page' }}
                    sx={{ display: { xs: 'none', sm: 'inline-flex' } }}
                >
                    My events
                </Button>
            ) : null}
        </Box>
    );
};

export default MainNav;
