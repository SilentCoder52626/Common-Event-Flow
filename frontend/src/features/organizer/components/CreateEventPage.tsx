import { Button, Card, CardContent, Stack, Typography } from '@mui/material';
import { useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate } from '@tanstack/react-router';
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
            <Stack spacing={1}>
                <Typography variant='h1'>Create event</Typography>
                <Typography color='text.secondary'>
                    Saved as a private draft. You can change everything until you publish.
                </Typography>
            </Stack>
            <Card>
                <CardContent>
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
