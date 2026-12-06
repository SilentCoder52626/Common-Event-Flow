import '@/lib/zodConfig'; // first: before any schema runs
// Self-hosted faces (the CSP allows fonts from this origin only). Latin only for the display serif.
import '@fontsource-variable/instrument-sans/wght.css';
import '@fontsource/instrument-serif/latin-400.css';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { AppProviders } from '@/app/AppProviders';
import { AppRouter } from '@/app/AppRouter';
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
            <AppRouter router={router} />
        </AppProviders>
    </StrictMode>,
);
