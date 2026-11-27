import EventOutlined from '@mui/icons-material/EventOutlined';
import LanguageOutlined from '@mui/icons-material/LanguageOutlined';
import PlaceOutlined from '@mui/icons-material/PlaceOutlined';
import { Box, Stack, Typography } from '@mui/material';
import React from 'react';
import { formatEventTimeRange, viewerTimeRange } from '~features/organizer/helpers/eventTime';
import { countryName } from '~features/organizer/helpers/locationForm';
import type { EventInstant, EventMode, Venue } from '~features/organizer/types';

const Line: React.FC<{ icon: React.ReactNode; children: React.ReactNode }> = ({
    icon,
    children,
}) => (
    <Stack direction='row' spacing={1.5} alignItems='flex-start'>
        <Box sx={{ color: 'text.secondary', pt: 0.25 }} aria-hidden>
            {icon}
        </Box>
        <Box>{children}</Box>
    </Stack>
);

interface EventFactsProps {
    timeZoneId: string;
    startsAt: EventInstant;
    endsAt: EventInstant;
    mode: EventMode;
    venue: Venue | null;
}

/**
 * When and where, as attendees see it (FR-DIS-06): the time in the event's own zone, named, plus
 * the visitor's own time when their clock reads differently. Only public facts: online events say
 * that join details come with a booking.
 */
export const EventFacts: React.FC<EventFactsProps> = ({
    timeZoneId,
    startsAt,
    endsAt,
    mode,
    venue,
}) => {
    const yours = viewerTimeRange(startsAt.utc, endsAt.utc, timeZoneId);
    return (
        <Stack spacing={1.5}>
            <Line icon={<EventOutlined fontSize='small' />}>
                <Typography>
                    {formatEventTimeRange(startsAt.utc, endsAt.utc, timeZoneId)}
                </Typography>
                <Typography variant='body2' color='text.secondary'>
                    Event time zone: {timeZoneId.replaceAll('_', ' ')}
                </Typography>
                {yours ? (
                    <Typography variant='body2' color='text.secondary'>
                        Your time: {yours}
                    </Typography>
                ) : null}
            </Line>
            {venue && mode !== 'Online' ? (
                <Line icon={<PlaceOutlined fontSize='small' />}>
                    <Typography>{venue.venueName}</Typography>
                    <Typography variant='body2' color='text.secondary'>
                        {[
                            venue.addressLine,
                            venue.city,
                            venue.region,
                            countryName(venue.countryCode) ?? venue.countryCode,
                        ]
                            .filter(Boolean)
                            .join(', ')}
                    </Typography>
                    {venue.instructions ? (
                        <Typography variant='body2' color='text.secondary'>
                            {venue.instructions}
                        </Typography>
                    ) : null}
                </Line>
            ) : null}
            {mode !== 'Physical' ? (
                <Line icon={<LanguageOutlined fontSize='small' />}>
                    <Typography>Online</Typography>
                    <Typography variant='body2' color='text.secondary'>
                        Join details are sent to attendees after booking.
                    </Typography>
                </Line>
            ) : null}
        </Stack>
    );
};

export default EventFacts;
