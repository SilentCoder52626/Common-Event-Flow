import EmailOutlined from '@mui/icons-material/EmailOutlined';
import EventOutlined from '@mui/icons-material/EventOutlined';
import PersonOffOutlined from '@mui/icons-material/PersonOffOutlined';
import LanguageOutlined from '@mui/icons-material/LanguageOutlined';
import LinkOutlined from '@mui/icons-material/LinkOutlined';
import PhoneOutlined from '@mui/icons-material/PhoneOutlined';
import {
    Avatar,
    Box,
    Button,
    Link as MuiLink,
    Pagination,
    Paper,
    Skeleton,
    Stack,
    Tab,
    Tabs,
    Typography,
} from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { Link, useNavigate } from '@tanstack/react-router';
import React from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { EmptyState } from '~components/EmptyState/EmptyState';
import { fonts } from '@/theme/tokens';
import { toApiError } from '@/lib/apiError';
import { eventsQueryKeys, publicOrganizersApi } from '../api/eventsApi';
import type { OrganizerEventsPeriod, PublicOrganizer } from '../types';
import { EventCardGrid, EventCardGridSkeleton } from './EventCardGrid';

const External: React.FC<{ href: string; icon: React.ReactNode; children: React.ReactNode }> = ({
    href,
    icon,
    children,
}) => (
    <Stack direction='row' spacing={0.75} alignItems='center'>
        <Box sx={{ color: 'text.secondary', display: 'flex' }} aria-hidden>
            {icon}
        </Box>
        <MuiLink
            href={href}
            {...(href.startsWith('http') ? { target: '_blank', rel: 'noopener noreferrer' } : {})}
        >
            {children}
        </MuiLink>
    </Stack>
);

const Profile: React.FC<{ organizer: PublicOrganizer }> = ({ organizer }) => (
    <Paper
        variant='outlined'
        component='header'
        sx={{
            p: { xs: 2.5, sm: 4 },
            display: 'flex',
            flexDirection: { xs: 'column', sm: 'row' },
            gap: 3,
            alignItems: { sm: 'flex-start' },
        }}
    >
        <Avatar
            src={organizer.logoUrl ?? undefined}
            alt=''
            sx={{
                width: 96,
                height: 96,
                fontSize: 40,
                fontFamily: fonts.serif,
                bgcolor: 'primary.main',
                color: 'primary.contrastText',
            }}
        >
            {organizer.displayName.charAt(0).toUpperCase()}
        </Avatar>
        <Stack spacing={1.5} sx={{ minWidth: 0 }}>
            <Box>
                <Typography variant='h1' sx={{ wordBreak: 'break-word' }}>
                    {organizer.displayName}
                </Typography>
                <Typography variant='body2' color='text.secondary'>
                    Organizing on CommonEventFlow since{' '}
                    {new Date(organizer.memberSince).toLocaleDateString(undefined, {
                        month: 'long',
                        year: 'numeric',
                    })}
                </Typography>
            </Box>
            {organizer.description ? (
                <Typography sx={{ whiteSpace: 'pre-line', maxWidth: 720 }}>
                    {organizer.description}
                </Typography>
            ) : null}
            <Stack direction='row' spacing={2.5} flexWrap='wrap' useFlexGap>
                {organizer.websiteUrl ? (
                    <External
                        href={organizer.websiteUrl}
                        icon={<LanguageOutlined fontSize='small' />}
                    >
                        Website
                    </External>
                ) : null}
                {organizer.publicEmail ? (
                    <External
                        href={`mailto:${organizer.publicEmail}`}
                        icon={<EmailOutlined fontSize='small' />}
                    >
                        {organizer.publicEmail}
                    </External>
                ) : null}
                {organizer.publicPhone ? (
                    <External
                        href={`tel:${organizer.publicPhone.replace(/\s+/g, '')}`}
                        icon={<PhoneOutlined fontSize='small' />}
                    >
                        {organizer.publicPhone}
                    </External>
                ) : null}
                {organizer.socialLinks.map((l) => (
                    <External key={l.url} href={l.url} icon={<LinkOutlined fontSize='small' />}>
                        {l.platform}
                    </External>
                ))}
            </Stack>
        </Stack>
    </Paper>
);

const Events: React.FC<{
    organizerId: string;
    period: OrganizerEventsPeriod;
    page: number;
    onPage: (page: number) => void;
}> = ({ organizerId, period, page, onPage }) => {
    const { data, error, isPending } = useQuery({
        queryKey: eventsQueryKeys.organizerEvents(organizerId, period, page),
        queryFn: () => publicOrganizersApi.listEvents(organizerId, period, page),
        placeholderData: keepPreviousData,
    });
    if (isPending) return <EventCardGridSkeleton />;
    if (error) return <ApiErrorAlert error={error} />;
    if (data.totalCount === 0) {
        return (
            <EmptyState
                live
                level={3}
                icon={<EventOutlined />}
                title={
                    period === 'upcoming' ? 'No upcoming events right now.' : 'No past events yet.'
                }
                description={
                    period === 'upcoming'
                        ? 'New events from this organizer appear here.'
                        : undefined
                }
            />
        );
    }
    return (
        <Stack spacing={2}>
            <EventCardGrid
                events={data.items}
                label={period === 'upcoming' ? 'Upcoming events' : 'Past events'}
            />
            {data.totalPages > 1 ? (
                <Pagination
                    page={data.page}
                    count={data.totalPages}
                    onChange={(_, next) => onPage(next)}
                    sx={{ alignSelf: 'center' }}
                />
            ) : null}
        </Stack>
    );
};

/** An organizer's public page (FR-DIS-09): their profile and their events. */
export const OrganizerPage: React.FC<{
    organizerId: string;
    period: OrganizerEventsPeriod;
    page: number;
}> = ({ organizerId, period, page }) => {
    const navigate = useNavigate();
    const profile = useQuery({
        queryKey: eventsQueryKeys.organizer(organizerId),
        queryFn: () => publicOrganizersApi.get(organizerId),
    });
    const go = (nextPeriod: OrganizerEventsPeriod, nextPage = 1) =>
        void navigate({
            to: '/organizers/$organizerId',
            params: { organizerId },
            search: {
                period: nextPeriod === 'past' ? 'past' : undefined,
                page: nextPage > 1 ? nextPage : undefined,
            },
        });

    if (profile.isPending) {
        return (
            <Stack spacing={4} role='status' aria-label='Loading organizer'>
                <Skeleton variant='rounded' height={180} />
                <EventCardGridSkeleton />
            </Stack>
        );
    }
    if (profile.error) {
        return toApiError(profile.error).status === 404 ? (
            <EmptyState
                level={1}
                icon={<PersonOffOutlined />}
                title='Organizer not found'
                description='This organizer does not exist or their page is not available.'
                actions={
                    <Button component={Link} to='/events' variant='contained'>
                        Explore events
                    </Button>
                }
            />
        ) : (
            <ApiErrorAlert error={profile.error} />
        );
    }

    return (
        <Stack spacing={4}>
            <Profile organizer={profile.data} />
            <Stack spacing={2}>
                <Tabs
                    value={period}
                    onChange={(_, next: OrganizerEventsPeriod) => go(next)}
                    aria-label='Events by period'
                >
                    <Tab value='upcoming' label='Upcoming' />
                    <Tab value='past' label='Past' />
                </Tabs>
                <Events
                    organizerId={organizerId}
                    period={period}
                    page={page}
                    onPage={(next) => go(period, next)}
                />
            </Stack>
        </Stack>
    );
};

export default OrganizerPage;
