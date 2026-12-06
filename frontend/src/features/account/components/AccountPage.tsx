import { Button, Stack } from '@mui/material';
import { useNavigate } from '@tanstack/react-router';
import React from 'react';
import { PageHeader } from '~components/PageHeader/PageHeader';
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
            <PageHeader
                title='Your account'
                description='Your name and phone number, and the devices you are signed in on.'
                actions={
                    <Button variant='outlined' onClick={() => void signOut()}>
                        Sign out
                    </Button>
                }
                sx={{ mb: 0 }}
            />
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
