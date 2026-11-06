import { RouterProvider } from '@tanstack/react-router';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { AppProviders } from '@/app/AppProviders';
import { createAppRouter } from '@/app/router';
import { createQueryClient } from '@/lib/queryClient';

const queryClient = createQueryClient();
const router = createAppRouter(queryClient);

const rootElement = document.getElementById('root');
if (!rootElement) {
    throw new Error('Root element #root not found.');
}

createRoot(rootElement).render(
    <StrictMode>
        <AppProviders queryClient={queryClient}>
            <RouterProvider router={router} />
        </AppProviders>
    </StrictMode>,
);
