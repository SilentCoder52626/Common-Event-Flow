import { createFileRoute } from '@tanstack/react-router';
import { SettingsPage } from '~features/admin/components/SettingsPage';

export const Route = createFileRoute('/_authenticated/admin/settings')({
    component: SettingsPage,
});
