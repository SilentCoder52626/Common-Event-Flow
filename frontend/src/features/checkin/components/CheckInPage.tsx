import { Box, Link as MuiLink, Stack, Typography } from '@mui/material';
import { useMutation, useQuery, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import { createLink } from '@tanstack/react-router';
import React, { useCallback, useRef, useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { organizerEventKeys, organizerEventsApi } from '~features/organizer/api/organizerEventsApi';
import { formatEventTimeRange } from '~features/organizer/helpers/eventTime';
import { checkInApi, checkInKeys } from '../api/checkInApi';
import type { CheckInInput, CheckInResult } from '../types';
import { CheckInResultPanel } from './CheckInResultPanel';
import { RecentCheckIns } from './RecentCheckIns';
import { ScannerPanel } from './ScannerPanel';
import { SearchPanel } from './SearchPanel';

const RouterLink = createLink(MuiLink);

/** The same code seen again within this time is the same scan, not a new one. */
export const repeatScanMs = 4_000;

const Desk: React.FC<{ eventId: string }> = ({ eventId }) => {
    const queryClient = useQueryClient();
    const { data: event } = useSuspenseQuery({
        queryKey: organizerEventKeys.detail(eventId),
        queryFn: () => organizerEventsApi.get(eventId),
    });
    const summary = useQuery({
        queryKey: checkInKeys.summary(eventId),
        queryFn: () => checkInApi.summary(eventId),
    });
    const [result, setResult] = useState<CheckInResult | null>(null);
    const lastScan = useRef<{ text: string; at: number } | null>(null);

    const checkIn = useMutation({
        mutationFn: (input: CheckInInput) => checkInApi.checkIn(eventId, input),
        onSuccess: async (answer) => {
            setResult(answer);
            if (!answer.admitted) navigator.vibrate?.([90, 60, 90]); // a refusal you can feel at a busy door
            await queryClient.invalidateQueries({ queryKey: checkInKeys.all(eventId) });
        },
    });

    const onScan = useCallback(
        (text: string) => {
            const now = Date.now();
            const last = lastScan.current;
            // A code held in front of the camera is read many times a second: act on it once.
            if (last && last.text === text && now - last.at < repeatScanMs) return;
            lastScan.current = { text, at: now };
            checkIn.mutate({ qr: text });
        },
        [checkIn],
    );

    return (
        <Stack spacing={3}>
            <Stack spacing={0.5}>
                <RouterLink
                    to='/organizer/events/$eventId'
                    params={{ eventId }}
                    search={{}}
                    sx={{ alignSelf: 'flex-start' }}
                >
                    Back to the event
                </RouterLink>
                <Typography variant='h1' sx={{ fontSize: { xs: '1.75rem', md: '2.25rem' } }}>
                    Check-in: {event.title}
                </Typography>
                <Typography color='text.secondary'>
                    {formatEventTimeRange(event.startsAt.utc, event.endsAt.utc, event.timeZoneId)}
                </Typography>
                {summary.data ? (
                    <Typography
                        sx={{ fontWeight: 600, fontVariantNumeric: 'tabular-nums' }}
                        role='status'
                        aria-live='polite'
                    >
                        {summary.data.checkedIn} of {summary.data.validTickets} checked in
                    </Typography>
                ) : null}
            </Stack>

            {/* One of each part. On a phone the answer comes first (it is what the door reads), then the
                tools, then the latest check-ins; on a wide screen the tools sit beside them. */}
            <Box
                sx={{
                    display: 'grid',
                    gap: { xs: 3, md: 4 },
                    gridTemplateColumns: { xs: '1fr', md: 'minmax(0, 1fr) minmax(0, 1fr)' },
                    gridTemplateAreas: {
                        xs: '"result" "tools" "recent"',
                        md: '"tools result" "tools recent"',
                    },
                    gridTemplateRows: { md: 'auto 1fr' },
                    alignItems: 'start',
                }}
            >
                <Stack spacing={2} sx={{ gridArea: 'result' }}>
                    <CheckInResultPanel result={result} timeZoneId={event.timeZoneId} />
                    <ApiErrorAlert error={checkIn.error} />
                </Stack>
                <Stack spacing={4} sx={{ gridArea: 'tools' }}>
                    <ScannerPanel onScan={onScan} paused={checkIn.isPending} />
                    <SearchPanel
                        eventId={eventId}
                        timeZoneId={event.timeZoneId}
                        busy={checkIn.isPending}
                        onCheckIn={(code) => checkIn.mutate({ code })}
                    />
                </Stack>
                <Box sx={{ gridArea: 'recent' }}>
                    <RecentCheckIns eventId={eventId} timeZoneId={event.timeZoneId} />
                </Box>
            </Box>
        </Stack>
    );
};

/** The door (FR-CHK-05..10, PRD §13.5): scan or find, then a clear yes or no. */
export const CheckInPage: React.FC<{ eventId: string }> = ({ eventId }) => (
    <QueryErrorBoundary fallbackTitle='Could not open check-in for this event.'>
        <SuspenseLoader minHeight={420} label='Opening check-in'>
            <Desk eventId={eventId} />
        </SuspenseLoader>
    </QueryErrorBoundary>
);

export default CheckInPage;
