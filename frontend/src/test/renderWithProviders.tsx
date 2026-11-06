import { render, type RenderResult } from '@testing-library/react';
import type React from 'react';
import { AppProviders } from '@/app/AppProviders';
import { createQueryClient } from '@/lib/queryClient';

/** Renders UI with the real app providers and a fresh, non-retrying query client. */
export function renderWithProviders(ui: React.ReactElement): RenderResult {
    const queryClient = createQueryClient();
    queryClient.setDefaultOptions({ queries: { retry: false } });
    return render(<AppProviders queryClient={queryClient}>{ui}</AppProviders>);
}
