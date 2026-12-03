import { createFileRoute } from '@tanstack/react-router';
import { AttentionPage } from '~features/admin/components/AttentionPage';

export const Route = createFileRoute('/_authenticated/admin/attention')({
    component: AttentionPage,
});
