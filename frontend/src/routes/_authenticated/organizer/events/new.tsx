import { createFileRoute } from '@tanstack/react-router';
import { CreateEventPage } from '~features/organizer/components/CreateEventPage';

export const Route = createFileRoute('/_authenticated/organizer/events/new')({
    component: CreateEventPage,
});
