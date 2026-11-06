import { render, type RenderResult } from '@testing-library/react';
import type React from 'react';
import { AppProviders } from '@/app/AppProviders';
import { createQueryClient } from '@/lib/queryClient';

/**
 * Renders a component with the app providers and a fresh, non-retrying query client. The real
 * session provider is left out (it calls the refresh endpoint); use renderApp for routed pages.
 */
export function renderWithProviders(ui: React.ReactElement): RenderResult {
    const queryClient = createQueryClient();
    queryClient.setDefaultOptions({ queries: { retry: false } });
    return render(
        <AppProviders queryClient={queryClient} withAuth={false}>
            {ui}
        </AppProviders>,
    );
}
