import { Box, Paper, Stack, Typography } from '@mui/material';
import React from 'react';

interface AuthCardProps {
    title: string;
    subtitle?: React.ReactNode;
    children: React.ReactNode;
    footer?: React.ReactNode;
}

/** Centered card used by every sign-in and account-recovery screen. */
export const AuthCard: React.FC<AuthCardProps> = ({ title, subtitle, children, footer }) => (
    <Box sx={{ display: 'flex', justifyContent: 'center', py: { xs: 1, sm: 4 } }}>
        <Paper variant='outlined' sx={{ width: '100%', maxWidth: 440, p: { xs: 3, sm: 4 } }}>
            <Stack spacing={3}>
                <Stack spacing={1}>
                    <Typography variant='h2' component='h1'>
                        {title}
                    </Typography>
                    {subtitle ? (
                        <Typography color='text.secondary' component='div'>
                            {subtitle}
                        </Typography>
                    ) : null}
                </Stack>
                {children}
                {footer ? (
                    <Typography variant='body2' color='text.secondary' component='div'>
                        {footer}
                    </Typography>
                ) : null}
            </Stack>
        </Paper>
    </Box>
);

export default AuthCard;
