import CheckCircleOutline from '@mui/icons-material/CheckCircleOutline';
import { Card, CardContent, Stack, Typography } from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import React from 'react';
import { systemApi, systemQueryKeys } from '../api/systemApi';

/** Confirms the browser can reach the backend through the API client. */
export const ApiStatusCard: React.FC = () => {
    const { data } = useSuspenseQuery({
        queryKey: systemQueryKeys.ping,
        queryFn: systemApi.ping,
    });

    // dateStyle/timeStyle cannot be combined with timeZoneName, so list the fields explicitly.
    const serverTime = new Date(data.serverTimeUtc).toLocaleString(undefined, {
        year: 'numeric',
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
        second: '2-digit',
        timeZoneName: 'short',
    });

    return (
        <Card>
            <CardContent>
                <Stack direction='row' spacing={1.5} alignItems='center'>
                    <CheckCircleOutline color='success' aria-hidden />
                    <div>
                        <Typography variant='subtitle1' component='p' fontWeight={600}>
                            API connected
                        </Typography>
                        <Typography variant='body2' color='text.secondary'>
                            Server time: {serverTime}
                        </Typography>
                    </div>
                </Stack>
            </CardContent>
        </Card>
    );
};

export default ApiStatusCard;
