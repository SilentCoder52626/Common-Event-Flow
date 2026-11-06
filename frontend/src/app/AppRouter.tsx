import { Box, CircularProgress } from '@mui/material';
import { RouterProvider } from '@tanstack/react-router';
import React, { useEffect } from 'react';
import { useAuth } from '@/hooks/useAuth';
import type { AppRouterInstance } from './router';

/**
 * Renders the router once the session is known, so route guards never redirect a signed-in user
 * to the login page during the brief silent sign-in on page load.
 */
export const AppRouter: React.FC<{ router: AppRouterInstance }> = ({ router }) => {
    const auth = useAuth();

    // Re-run route guards (beforeLoad) whenever the user signs in or out.
    useEffect(() => {
        if (auth.status !== 'loading') {
            void router.invalidate();
        }
    }, [auth.status, router]);

    if (auth.status === 'loading') {
        return (
            <Box
                role='status'
                aria-label='Loading'
                sx={{ display: 'grid', placeItems: 'center', minHeight: '100vh' }}
            >
                <CircularProgress />
            </Box>
        );
    }

    return <RouterProvider router={router} context={{ auth }} />;
};

export default AppRouter;
