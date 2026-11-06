import { Button, Stack, Typography } from '@mui/material';
import { Link } from '@tanstack/react-router';
import React from 'react';

export const NotFoundPage: React.FC = () => (
    <Stack spacing={2} alignItems='flex-start'>
        <Typography variant='h1'>Page not found</Typography>
        <Typography color='text.secondary'>
            The page you are looking for does not exist or has moved.
        </Typography>
        <Button component={Link} to='/' variant='contained'>
            Go to home
        </Button>
    </Stack>
);

export default NotFoundPage;
