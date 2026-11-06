import { Outlet } from '@tanstack/react-router';
import React from 'react';
import { AppLayout } from './AppLayout';

/** Root route component: the shared page frame around the matched child route. */
export const RootLayout: React.FC = () => (
    <AppLayout>
        <Outlet />
    </AppLayout>
);

export default RootLayout;
