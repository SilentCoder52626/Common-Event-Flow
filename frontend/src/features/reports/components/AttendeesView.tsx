import DownloadOutlined from '@mui/icons-material/DownloadOutlined';
import {
    Box,
    Button,
    Chip,
    MenuItem,
    Pagination,
    Stack,
    Table,
    TableBody,
    TableCell,
    TableHead,
    TableRow,
    TextField,
    Typography,
} from '@mui/material';
import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query';
import { ScrollTable } from '~components/ScrollTable/ScrollTable';
import React, { useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { bookingStatusLabels } from '~features/bookings/helpers/bookingLabels';
import { formatEventDateTime } from '~features/organizer/helpers/eventTime';
import { reportKeys, reportsApi } from '../api/reportsApi';
import { fileSaver } from '../helpers/saveFile';
import type { AttendeeQuery, AttendeeScope } from '../types';

export const pageSize = 50;

const scopes: { value: AttendeeScope; label: string }[] = [
    { value: 'Confirmed', label: 'Confirmed' },
    { value: 'Active', label: 'Confirmed and unpaid' },
    { value: 'Cancelled', label: 'Cancelled' },
    { value: 'All', label: 'Everyone' },
];

interface AttendeesViewProps {
    eventId: string;
    query: AttendeeQuery;
    page: number;
    onChange: (query: AttendeeQuery, page: number) => void;
}

/** The attendee list (FR-DASH-05) with its filters, and the CSV download (FR-DASH-08). */
export const AttendeesView: React.FC<AttendeesViewProps> = ({ eventId, query, page, onChange }) => {
    const { showSuccess } = useMuiSnackbar();
    const [text, setText] = useState(query.search ?? '');
    const list = useQuery({
        queryKey: reportKeys.attendees(eventId, query, page),
        queryFn: () => reportsApi.attendees(eventId, query, page, pageSize),
        placeholderData: keepPreviousData, // refetch keeps the frame: no flash between pages or filters
    });
    const download = useMutation({
        mutationFn: () => reportsApi.exportAttendees(eventId, query),
        onSuccess: ({ blob, fileName }) => {
            fileSaver.save(blob, fileName);
            showSuccess('Attendee list downloaded.');
        },
    });
    const data = list.data;
    const zone = data?.timeZoneId ?? 'UTC';

    return (
        <Stack spacing={2.5}>
            {/* One row of filters above what they scope. */}
            <Stack
                component='form'
                role='search'
                direction={{ xs: 'column', md: 'row' }}
                spacing={1.5}
                alignItems={{ md: 'center' }}
                onSubmit={(e: React.FormEvent) => {
                    e.preventDefault();
                    onChange({ ...query, search: text.trim() || undefined }, 1);
                }}
            >
                <TextField
                    label='Name, email, ticket code or booking'
                    size='small'
                    value={text}
                    onChange={(e) => setText(e.target.value)}
                    sx={{ minWidth: { md: 300 } }}
                    slotProps={{ htmlInput: { maxLength: 100, enterKeyHint: 'search' } }}
                />
                <TextField
                    select
                    size='small'
                    label='Bookings'
                    value={query.scope ?? 'Confirmed'}
                    onChange={(e) =>
                        onChange({ ...query, scope: e.target.value as AttendeeScope }, 1)
                    }
                    sx={{ minWidth: 200 }}
                >
                    {scopes.map((s) => (
                        <MenuItem key={s.value} value={s.value}>
                            {s.label}
                        </MenuItem>
                    ))}
                </TextField>
                <TextField
                    select
                    size='small'
                    label='Check-in'
                    value={query.checkedIn === undefined ? 'any' : query.checkedIn ? 'in' : 'out'}
                    onChange={(e) =>
                        onChange(
                            {
                                ...query,
                                checkedIn:
                                    e.target.value === 'any' ? undefined : e.target.value === 'in',
                            },
                            1,
                        )
                    }
                    sx={{ minWidth: 160 }}
                >
                    <MenuItem value='any'>Anyone</MenuItem>
                    <MenuItem value='in'>Checked in</MenuItem>
                    <MenuItem value='out'>Not yet in</MenuItem>
                </TextField>
                <Button type='submit' variant='outlined'>
                    Search
                </Button>
                <Box sx={{ flex: 1 }} />
                <Button
                    variant='contained'
                    startIcon={<DownloadOutlined />}
                    onClick={() => download.mutate()}
                    disabled={download.isPending || data?.attendees.totalCount === 0}
                >
                    {download.isPending ? 'Preparing…' : 'Download CSV'}
                </Button>
            </Stack>
            <ApiErrorAlert error={list.error ?? download.error} />

            {data ? (
                <Typography role='status' color='text.secondary'>
                    {data.attendees.totalCount === 1
                        ? '1 attendee'
                        : `${data.attendees.totalCount.toLocaleString()} attendees`}
                </Typography>
            ) : null}

            {data && data.attendees.totalCount === 0 ? (
                <Typography sx={{ py: 3 }}>
                    {query.search ||
                    query.checkedIn !== undefined ||
                    (query.scope && query.scope !== 'Confirmed')
                        ? 'Nobody matches these filters.'
                        : 'No confirmed attendees yet. People appear here once their booking is confirmed.'}
                </Typography>
            ) : null}

            {data && data.attendees.totalCount > 0 ? (
                <ScrollTable
                    label='Attendees'
                    sx={{ opacity: list.isPlaceholderData ? 0.6 : 1, transition: 'opacity 120ms' }}
                >
                    <Table size='small' aria-label='Attendees'>
                        <TableHead>
                            <TableRow>
                                <TableCell>Attendee</TableCell>
                                <TableCell>Admits</TableCell>
                                <TableCell>Ticket</TableCell>
                                <TableCell>Checked in</TableCell>
                                <TableCell>Booking</TableCell>
                            </TableRow>
                        </TableHead>
                        <TableBody>
                            {data.attendees.items.map((a) => (
                                <TableRow key={a.attendeeId}>
                                    <TableCell>
                                        <Typography sx={{ fontWeight: 600 }}>{a.name}</Typography>
                                        <Typography
                                            variant='body2'
                                            color='text.secondary'
                                            sx={{ overflowWrap: 'anywhere' }}
                                        >
                                            {a.email}
                                            {a.phone ? `, ${a.phone}` : ''}
                                        </Typography>
                                        {a.answers.map((x) => (
                                            <Typography
                                                key={x.questionId}
                                                variant='body2'
                                                color='text.secondary'
                                            >
                                                {x.question}: {x.answer}
                                            </Typography>
                                        ))}
                                    </TableCell>
                                    <TableCell>{a.admission}</TableCell>
                                    <TableCell
                                        sx={{
                                            whiteSpace: 'nowrap',
                                            fontVariantNumeric: 'tabular-nums',
                                        }}
                                    >
                                        {a.ticketCode ?? '—'}
                                        {a.ticketStatus === 'Void' ? (
                                            <Chip size='small' label='Cancelled' sx={{ ml: 1 }} />
                                        ) : null}
                                    </TableCell>
                                    <TableCell>
                                        {a.checkedInAtUtc
                                            ? formatEventDateTime(a.checkedInAtUtc, zone)
                                            : 'Not yet'}
                                    </TableCell>
                                    <TableCell>
                                        <Typography sx={{ whiteSpace: 'nowrap' }}>
                                            {a.bookingNumber}
                                        </Typography>
                                        <Typography variant='body2' color='text.secondary'>
                                            {bookingStatusLabels[a.bookingStatus]}
                                            {a.bookedByEmail.toLowerCase() !== a.email.toLowerCase()
                                                ? `, booked by ${a.bookedByName}`
                                                : ''}
                                        </Typography>
                                    </TableCell>
                                </TableRow>
                            ))}
                        </TableBody>
                    </Table>
                </ScrollTable>
            ) : null}

            {data && data.attendees.totalPages > 1 ? (
                <Pagination
                    page={data.attendees.page}
                    count={data.attendees.totalPages}
                    onChange={(_, next) => onChange(query, next)}
                    sx={{ alignSelf: 'center' }}
                />
            ) : null}
        </Stack>
    );
};

export default AttendeesView;
