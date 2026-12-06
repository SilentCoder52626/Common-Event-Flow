import { Button, Card, CardContent, Stack } from '@mui/material';
import { useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate } from '@tanstack/react-router';
import { BackLink } from '~components/BackLink/BackLink';
import { PageHeader } from '~components/PageHeader/PageHeader';
import React, { useMemo } from 'react';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { organizerEventKeys, organizerEventsApi } from '../api/organizerEventsApi';
import { emptyEventForm, toCreateRequest } from '../helpers/eventForm';
import { browserTimeZone } from '../helpers/eventTime';
import { EventDetailsForm } from './EventDetailsForm';

/** Creates an event as a private draft; details, tickets and publishing follow on its page. */
export const CreateEventPage: React.FC = () => {
    const queryClient = useQueryClient();
    const navigate = useNavigate();
    const { showSuccess } = useMuiSnackbar();
    const initial = useMemo(() => emptyEventForm(browserTimeZone()), []);

    return (
        <Stack spacing={3} sx={{ maxWidth: 880 }}>
            <PageHeader
                context={<BackLink to='/organizer/events'>My events</BackLink>}
                title='Create event'
                description='Start with the basics. It is saved as a private draft, and you add tickets, images and the rest next. Nothing is public until you publish.'
                sx={{ mb: 0 }}
            />
            <Card>
                <CardContent sx={{ p: { xs: 2.5, sm: 4 } }}>
                    <EventDetailsForm
                        values={initial}
                        submitLabel='Save draft'
                        showMode
                        onSubmit={async (values) => {
                            const created = await organizerEventsApi.create(
                                toCreateRequest(values),
                            );
                            queryClient.setQueryData(
                                organizerEventKeys.detail(created.id),
                                created,
                            );
                            await queryClient.invalidateQueries({
                                queryKey: organizerEventKeys.lists(),
                            });
                            showSuccess('Draft saved. Only you can see it until you publish.');
                            await navigate({
                                to: '/organizer/events/$eventId',
                                params: { eventId: created.id },
                            });
                        }}
                        secondaryAction={
                            <Button component={Link} to='/organizer/events'>
                                Cancel
                            </Button>
                        }
                    />
                </CardContent>
            </Card>
        </Stack>
    );
};

export default CreateEventPage;
