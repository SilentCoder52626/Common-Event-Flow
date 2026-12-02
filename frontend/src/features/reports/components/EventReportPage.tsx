import { Chip, Link as MuiLink, Stack, Tab, Tabs, Typography } from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { createLink } from '@tanstack/react-router';
import React from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { organizerEventKeys, organizerEventsApi } from '~features/organizer/api/organizerEventsApi';
import { statusColors, statusLabels } from '~features/organizer/helpers/eventLabels';
import { formatEventTimeRange } from '~features/organizer/helpers/eventTime';
import type { AttendeeQuery, ReportFilter } from '../types';
import { AttendeesView } from './AttendeesView';
import { OverviewView } from './OverviewView';

const RouterLink = createLink(MuiLink);

export type ReportView = 'overview' | 'attendees';

interface EventReportPageProps {
    eventId: string;
    view: ReportView;
    query: AttendeeQuery;
    page: number;
    filter: ReportFilter;
    onNavigate: (view: ReportView, query: AttendeeQuery, page: number) => void;
    onFilterChange: (filter: ReportFilter) => void;
}

const Header: React.FC<{ eventId: string }> = ({ eventId }) => {
    const { data: event } = useSuspenseQuery({
        queryKey: organizerEventKeys.detail(eventId),
        queryFn: () => organizerEventsApi.get(eventId),
    });
    return (
        <Stack spacing={0.75}>
            <RouterLink
                to='/organizer/events/$eventId'
                params={{ eventId }}
                search={{}}
                sx={{ alignSelf: 'flex-start' }}
            >
                Back to the event
            </RouterLink>
            <Stack direction='row' spacing={1.5} alignItems='center' flexWrap='wrap' useFlexGap>
                <Typography variant='h1' sx={{ fontSize: { xs: '1.75rem', md: '2.25rem' } }}>
                    Reports: {event.title}
                </Typography>
                <Chip label={statusLabels[event.status]} color={statusColors[event.status]} />
            </Stack>
            <Typography color='text.secondary'>
                {formatEventTimeRange(event.startsAt.utc, event.endsAt.utc, event.timeZoneId)}
            </Typography>
        </Stack>
    );
};

/** An event's reports for its organizer: the overview and the attendee list (Phase 9.3). */
export const EventReportPage: React.FC<EventReportPageProps> = ({
    eventId,
    view,
    query,
    page,
    filter,
    onNavigate,
    onFilterChange,
}) => (
    <QueryErrorBoundary fallbackTitle='Could not load the reports for this event.'>
        <Stack spacing={3}>
            <SuspenseLoader minHeight={96} label='Loading event'>
                <Header eventId={eventId} />
            </SuspenseLoader>
            <Tabs
                value={view}
                onChange={(_, next: ReportView) =>
                    onNavigate(next, next === 'attendees' ? query : {}, 1)
                }
                aria-label='Report'
                sx={{ borderBottom: 1, borderColor: 'divider' }}
            >
                <Tab value='overview' label='Overview' />
                <Tab value='attendees' label='Attendees' />
            </Tabs>
            {view === 'overview' ? (
                <OverviewView eventId={eventId} filter={filter} onFilterChange={onFilterChange} />
            ) : (
                <AttendeesView
                    eventId={eventId}
                    query={query}
                    page={page}
                    onChange={(q, p) => onNavigate('attendees', q, p)}
                />
            )}
        </Stack>
    </QueryErrorBoundary>
);

export default EventReportPage;
