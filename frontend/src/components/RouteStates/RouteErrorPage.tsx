import { Alert, Button, Stack, Typography } from '@mui/material';
import type { ErrorComponentProps } from '@tanstack/react-router';
import React from 'react';
import { toApiError } from '@/lib/apiError';

/** Shown when a route fails to render or load. Never shows stack traces to users. */
export const RouteErrorPage: React.FC<ErrorComponentProps> = ({ error, reset }) => {
    const apiError = toApiError(error);
    return (
        <Stack spacing={2.5} alignItems='flex-start' sx={{ maxWidth: 640 }}>
            <Typography variant='h1'>Something went wrong</Typography>
            <Typography color='text.secondary'>
                This page could not be shown. Trying again usually helps; if it keeps happening,
                quote the reference below when you contact support.
            </Typography>
            <Alert severity='error' sx={{ width: '100%' }}>
                {apiError.message}
                {apiError.traceId ? ` Reference: ${apiError.traceId}` : null}
            </Alert>
            <Button variant='contained' onClick={reset}>
                Try again
            </Button>
        </Stack>
    );
};

export default RouteErrorPage;
