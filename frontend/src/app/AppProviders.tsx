import { CssBaseline } from '@mui/material';
import { ThemeProvider } from '@mui/material/styles';
import { QueryClientProvider, type QueryClient } from '@tanstack/react-query';
import React from 'react';
import { SnackbarProvider } from '~components/Snackbar/SnackbarProvider';
import { AuthProvider } from '~features/auth/context/AuthProvider';
import { theme } from '@/theme/theme';

interface AppProvidersProps {
    queryClient: QueryClient;
    children: React.ReactNode;
    /** Component tests can opt out of the real session (which calls the refresh endpoint). */
    withAuth?: boolean;
}

/** Global providers, shared by the app and by component tests. */
export const AppProviders: React.FC<AppProvidersProps> = ({
    queryClient,
    children,
    withAuth = true,
}) => (
    <ThemeProvider theme={theme} defaultMode='system'>
        <CssBaseline enableColorScheme />
        <QueryClientProvider client={queryClient}>
            <SnackbarProvider>
                {withAuth ? <AuthProvider>{children}</AuthProvider> : children}
            </SnackbarProvider>
        </QueryClientProvider>
    </ThemeProvider>
);

export default AppProviders;
