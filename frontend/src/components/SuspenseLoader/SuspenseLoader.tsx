import { Box, CircularProgress, Fade } from '@mui/material';
import React, { Suspense } from 'react';

interface SuspenseLoaderProps {
    children: React.ReactNode;
    /** Reserve space while loading to avoid layout shift. */
    minHeight?: number | string;
    label?: string;
}

/** Suspense boundary with a delayed, fading spinner (no flash for fast loads). */
export const SuspenseLoader: React.FC<SuspenseLoaderProps> = ({
    children,
    minHeight = 160,
    label = 'Loading',
}) => (
    <Suspense
        fallback={
            <Fade in style={{ transitionDelay: '200ms' }} unmountOnExit>
                <Box
                    role='status'
                    aria-live='polite'
                    sx={{ display: 'grid', placeItems: 'center', minHeight }}
                >
                    <CircularProgress aria-label={label} />
                </Box>
            </Fade>
        }
    >
        {children}
    </Suspense>
);

export default SuspenseLoader;
