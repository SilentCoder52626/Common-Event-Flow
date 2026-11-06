import { Stack, Typography } from '@mui/material';
import React from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { ApiStatusCard } from '~features/system';

/** Placeholder home page; event discovery replaces it in Phase 4.4. */
export const HomePage: React.FC = () => (
    <Stack spacing={4}>
        <Stack spacing={1.5} sx={{ maxWidth: 720 }}>
            <Typography variant='h1'>Find events. Book your place.</Typography>
            <Typography variant='body1' color='text.secondary'>
                Conferences, workshops, webinars and appointments, all bookable in one place. Event
                discovery arrives in a later phase.
            </Typography>
        </Stack>

        <section aria-label='System status' style={{ maxWidth: 480 }}>
            <QueryErrorBoundary fallbackTitle='API unreachable.'>
                <SuspenseLoader minHeight={88} label='Checking API connection'>
                    <ApiStatusCard />
                </SuspenseLoader>
            </QueryErrorBoundary>
        </section>
    </Stack>
);

export default HomePage;
