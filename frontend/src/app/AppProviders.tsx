import { CssBaseline } from '@mui/material';
import { ThemeProvider } from '@mui/material/styles';
import { QueryClientProvider, type QueryClient } from '@tanstack/react-query';
import React from 'react';
import { SnackbarProvider } from '~components/Snackbar/SnackbarProvider';
import { theme } from '@/theme/theme';

interface AppProvidersProps {
    queryClient: QueryClient;
    children: React.ReactNode;
}

/** Global providers, shared by the app and by component tests. */
export const AppProviders: React.FC<AppProvidersProps> = ({ queryClient, children }) => (
    <ThemeProvider theme={theme} defaultMode='system'>
        <CssBaseline enableColorScheme />
        <QueryClientProvider client={queryClient}>
            <SnackbarProvider>{children}</SnackbarProvider>
        </QueryClientProvider>
    </ThemeProvider>
);

export default AppProviders;
