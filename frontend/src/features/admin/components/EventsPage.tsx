import MoreVertOutlined from '@mui/icons-material/MoreVertOutlined';
import {
    Box,
    IconButton,
    Menu,
    MenuItem,
    Stack,
    Table,
    TableBody,
    TableCell,
    TableHead,
    TableRow,
    TextField,
    Typography,
} from '@mui/material';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { TextLink } from '~components/TextLink/TextLink';
import React, { useState } from 'react';
import { visuallyHidden } from '@/lib/a11y';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import type { EventModeration, EventStatus } from '~features/organizer/types';
import { adminApi, adminKeys } from '../api/adminApi';
import { counted, formatWallClock } from '../helpers/format';
import {
    eventStatuses,
    eventStatusLooks,
    moderationActions,
    moderationChoices,
    moderationLooks,
    moderations,
} from '../helpers/labels';
import type { AdminEvent, EventQuery, ModerationAction } from '../types';
import { AdminPageHeader, FilterBar, ListFrame, StatusChip } from './AdminParts';

import { ReasonDialog } from './ReasonDialog';

// Public event pages and listings are cached under 'events'.
const publicEventsKey = ['events'] as const;

interface EventsPageProps {
    query: EventQuery;
    page: number;
    onNavigate: (query: EventQuery, page: number) => void;
}

/** The actions an event can take now, behind one button per row. */
const ModerateMenu: React.FC<{ event: AdminEvent; onPick: (action: ModerationAction) => void }> = ({
    event,
    onPick,
}) => {
    const [anchor, setAnchor] = useState<HTMLElement | null>(null);
    const choices = moderationChoices(event.status, event.moderation);
    if (choices.length === 0) return null;
    const menuId = `moderate-${event.id}`;
    return (
        <>
            <IconButton
                aria-label={`Moderate ${event.title}`}
                aria-haspopup='menu'
                aria-controls={anchor ? menuId : undefined}
                aria-expanded={anchor ? 'true' : undefined}
                onClick={(e) => setAnchor(e.currentTarget)}
            >
                <MoreVertOutlined />
            </IconButton>
            <Menu id={menuId} anchorEl={anchor} open={!!anchor} onClose={() => setAnchor(null)}>
                {choices.map((action) => (
                    <MenuItem
                        key={action}
                        onClick={() => {
                            setAnchor(null);
                            onPick(action);
                        }}
                        sx={
                            moderationActions[action].destructive
                                ? { color: 'error.main' }
                                : undefined
                        }
                    >
                        {moderationActions[action].label}
                    </MenuItem>
                ))}
            </Menu>
        </>
    );
};

/** Every event, drafts included, and moderating them (FR-ADM-02/03). */
export const EventsPage: React.FC<EventsPageProps> = ({ query, page, onNavigate }) => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const [text, setText] = useState(query.search ?? '');
    const [acting, setActing] = useState<{ event: AdminEvent; action: ModerationAction } | null>(
        null,
    );
    const list = useQuery({
        queryKey: adminKeys.events(query, page),
        queryFn: () => adminApi.listEvents(query, page),
        placeholderData: keepPreviousData,
    });
    const filtered = !!query.search || !!query.status || !!query.moderation;

    return (
        <Stack spacing={3}>
            <AdminPageHeader
                title='Events'
                description='Every event on the platform. Hide one from search, suspend it while you look into a report, or remove it for good.'
            />
            <FilterBar
                label='Title, organizer name or email'
                text={text}
                onText={setText}
                onSubmit={() => onNavigate({ ...query, search: text.trim() || undefined }, 1)}
                onClear={
                    filtered
                        ? () => {
                              setText('');
                              onNavigate({}, 1);
                          }
                        : undefined
                }
            >
                <TextField
                    select
                    size='small'
                    label='Status'
                    value={query.status ?? ''}
                    onChange={(e) =>
                        onNavigate(
                            {
                                ...query,
                                status: (e.target.value || undefined) as EventStatus | undefined,
                            },
                            1,
                        )
                    }
                    sx={{ minWidth: 150 }}
                >
                    <MenuItem value=''>Any status</MenuItem>
                    {eventStatuses.map((s) => (
                        <MenuItem key={s} value={s}>
                            {eventStatusLooks[s].label}
                        </MenuItem>
                    ))}
                </TextField>
                <TextField
                    select
                    size='small'
                    label='Moderation'
                    value={query.moderation ?? ''}
                    onChange={(e) =>
                        onNavigate(
                            {
                                ...query,
                                moderation: (e.target.value || undefined) as
                                    EventModeration | undefined,
                            },
                            1,
                        )
                    }
                    sx={{ minWidth: 190 }}
                >
                    <MenuItem value=''>Any</MenuItem>
                    {moderations.map((m) => (
                        <MenuItem key={m} value={m}>
                            {moderationLooks[m].label}
                        </MenuItem>
                    ))}
                </TextField>
            </FilterBar>
            <ListFrame
                query={list}
                count={counted('event', 'events')}
                noMatch='No event matches these filters.'
                empty='No events yet.'
                filtered={filtered}
                onPage={(next) => onNavigate(query, next)}
            >
                {(events) => (
                    <Table aria-label='Events' sx={{ minWidth: 760 }}>
                        <TableHead>
                            <TableRow>
                                <TableCell>Event</TableCell>
                                <TableCell>Organizer</TableCell>
                                <TableCell>Status</TableCell>
                                <TableCell align='right'>Confirmed</TableCell>
                                <TableCell>
                                    <Box component='span' sx={visuallyHidden}>
                                        Actions
                                    </Box>
                                </TableCell>
                            </TableRow>
                        </TableHead>
                        <TableBody>
                            {events.map((e) => {
                                const isPublic =
                                    e.status === 'Published' && e.moderation !== 'Suspended';
                                return (
                                    <TableRow key={e.id} hover>
                                        <TableCell sx={{ maxWidth: 300 }}>
                                            {isPublic ? (
                                                <TextLink
                                                    to='/events/$slug'
                                                    params={{ slug: e.slug }}
                                                    sx={{ fontWeight: 600 }}
                                                >
                                                    {e.title}
                                                </TextLink>
                                            ) : (
                                                <Typography sx={{ fontWeight: 600 }}>
                                                    {e.title}
                                                </Typography>
                                            )}
                                            <Typography variant='body2' color='text.secondary'>
                                                Starts {formatWallClock(e.startsAt.local)}
                                            </Typography>
                                        </TableCell>
                                        <TableCell sx={{ maxWidth: 220 }}>
                                            <TextLink
                                                to='/admin/users/$userId'
                                                params={{ userId: e.organizerUserId }}
                                            >
                                                {e.organizerName}
                                            </TextLink>
                                            <Typography
                                                variant='body2'
                                                color='text.secondary'
                                                sx={{ overflowWrap: 'anywhere' }}
                                            >
                                                {e.organizerEmail}
                                            </Typography>
                                        </TableCell>
                                        <TableCell sx={{ maxWidth: 260 }}>
                                            <Stack
                                                direction='row'
                                                spacing={0.5}
                                                flexWrap='wrap'
                                                useFlexGap
                                            >
                                                <StatusChip look={eventStatusLooks[e.status]} />
                                                {e.moderation !== 'None' ? (
                                                    <StatusChip
                                                        look={moderationLooks[e.moderation]}
                                                    />
                                                ) : null}
                                            </Stack>
                                            {e.moderation !== 'None' && e.moderationReason ? (
                                                <Typography
                                                    variant='body2'
                                                    color='text.secondary'
                                                    sx={{ mt: 0.5 }}
                                                >
                                                    {e.moderationReason}
                                                </Typography>
                                            ) : null}
                                        </TableCell>
                                        <TableCell
                                            align='right'
                                            sx={{ fontVariantNumeric: 'tabular-nums' }}
                                        >
                                            {e.confirmedPlaces > 0 ? (
                                                <TextLink
                                                    to='/admin/bookings'
                                                    search={{ event: e.id }}
                                                    aria-label={`${e.confirmedPlaces} confirmed places: see the bookings for ${e.title}`}
                                                >
                                                    {e.confirmedPlaces.toLocaleString()}
                                                </TextLink>
                                            ) : (
                                                0
                                            )}
                                        </TableCell>
                                        <TableCell align='right'>
                                            <ModerateMenu
                                                event={e}
                                                onPick={(action) => setActing({ event: e, action })}
                                            />
                                        </TableCell>
                                    </TableRow>
                                );
                            })}
                        </TableBody>
                    </Table>
                )}
            </ListFrame>
            {acting ? (
                <ReasonDialog
                    title={`${moderationActions[acting.action].label}: ${acting.event.title}`}
                    consequence={moderationActions[acting.action].consequence}
                    destructive={moderationActions[acting.action].destructive}
                    confirmLabel={moderationActions[acting.action].label}
                    pendingLabel='Saving…'
                    reasonHelp='The organizer is sent it; kept in the audit log.'
                    submit={(reason) =>
                        adminApi.moderateEvent(acting.event.id, acting.action, reason)
                    }
                    onDone={(updated) => {
                        void queryClient.invalidateQueries({ queryKey: adminKeys.eventsAll });
                        void queryClient.invalidateQueries({ queryKey: adminKeys.auditAll });
                        // Public listings change with it.
                        void queryClient.invalidateQueries({ queryKey: publicEventsKey });
                        showSuccess(
                            `${updated.title} is ${moderationActions[acting.action].done}.`,
                        );
                        setActing(null);
                    }}
                    onClose={() => setActing(null)}
                />
            ) : null}
        </Stack>
    );
};

export default EventsPage;
