import { Button, Stack, Typography } from '@mui/material';
import { useNavigate } from '@tanstack/react-router';
import React from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { useAuth } from '@/hooks/useAuth';
import { ProfileCard } from './ProfileCard';
import { SessionsCard } from './SessionsCard';

export const AccountPage: React.FC = () => {
    const { logout } = useAuth();
    const navigate = useNavigate();

    const signOut = async (): Promise<void> => {
        await logout();
        await navigate({ to: '/' });
    };

    return (
        <Stack spacing={3} sx={{ maxWidth: 720 }}>
            <Stack
                direction='row'
                justifyContent='space-between'
                alignItems='center'
                flexWrap='wrap'
                useFlexGap
                spacing={2}
            >
                <Typography variant='h1'>Your account</Typography>
                <Button variant='outlined' onClick={() => void signOut()}>
                    Sign out
                </Button>
            </Stack>
            <QueryErrorBoundary fallbackTitle='Could not load your profile.'>
                <SuspenseLoader minHeight={320} label='Loading profile'>
                    <ProfileCard />
                </SuspenseLoader>
            </QueryErrorBoundary>
            <QueryErrorBoundary fallbackTitle='Could not load your devices.'>
                <SuspenseLoader minHeight={200} label='Loading devices'>
                    <SessionsCard />
                </SuspenseLoader>
            </QueryErrorBoundary>
        </Stack>
    );
};

export default AccountPage;
