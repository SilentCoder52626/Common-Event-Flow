import {
    Chip,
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
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { TextLink } from '~components/TextLink/TextLink';
import React, { useState } from 'react';
import type { BookingStatus } from '~features/bookings/types';
import { formatMoney } from '~features/organizer/helpers/money';
import { adminApi, adminKeys } from '../api/adminApi';
import { counted, formatInstant } from '../helpers/format';
import { bookingStatuses, bookingStatusLooks } from '../helpers/labels';
import type { BookingQuery } from '../types';
import { AdminPageHeader, FilterBar, ListFrame, StatusChip } from './AdminParts';

interface BookingsPageProps {
    query: BookingQuery;
    page: number;
    onNavigate: (query: BookingQuery, page: number) => void;
}

/** Find any booking, e.g. for someone who calls about one (FR-ADM-05). */
export const BookingsPage: React.FC<BookingsPageProps> = ({ query, page, onNavigate }) => {
    const [text, setText] = useState(query.search ?? '');
    const list = useQuery({
        queryKey: adminKeys.bookings(query, page),
        queryFn: () => adminApi.listBookings(query, page),
        placeholderData: keepPreviousData,
    });
    const filtered = !!query.search || !!query.status || !!query.eventId;

    return (
        <Stack spacing={3}>
            <AdminPageHeader
                title='Bookings'
                description='Search by booking number, however it was written down, or by the booker or the event.'
            />
            <FilterBar
                label='Booking number, booker or event'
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
                                status: (e.target.value || undefined) as BookingStatus | undefined,
                            },
                            1,
                        )
                    }
                    sx={{ minWidth: 190 }}
                >
                    <MenuItem value=''>Any status</MenuItem>
                    {bookingStatuses.map((s) => (
                        <MenuItem key={s} value={s}>
                            {bookingStatusLooks[s].label}
                        </MenuItem>
                    ))}
                </TextField>
            </FilterBar>
            {query.eventId ? (
                <Chip
                    label='Only one event'
                    onDelete={() => onNavigate({ ...query, eventId: undefined }, 1)}
                    sx={{ alignSelf: 'flex-start' }}
                />
            ) : null}
            <ListFrame
                query={list}
                count={counted('booking', 'bookings')}
                noMatch='No booking matches these filters. Booking numbers look like EF-7K2M-9Q4X.'
                empty='No bookings yet.'
                filtered={filtered}
                onPage={(next) => onNavigate(query, next)}
            >
                {(bookings) => (
                    <Table aria-label='Bookings' sx={{ minWidth: 760 }}>
                        <TableHead>
                            <TableRow>
                                <TableCell>Booking</TableCell>
                                <TableCell>Booker</TableCell>
                                <TableCell align='right'>Total</TableCell>
                                <TableCell>Status</TableCell>
                                <TableCell>Booked</TableCell>
                            </TableRow>
                        </TableHead>
                        <TableBody>
                            {bookings.map((b) => (
                                <TableRow key={b.id} hover>
                                    <TableCell sx={{ maxWidth: 280 }}>
                                        <TextLink
                                            to='/admin/bookings/$bookingId'
                                            params={{ bookingId: b.id }}
                                            sx={{ fontWeight: 600, whiteSpace: 'nowrap' }}
                                        >
                                            {b.number}
                                        </TextLink>
                                        <Typography variant='body2' color='text.secondary'>
                                            {b.eventTitle}
                                        </Typography>
                                    </TableCell>
                                    <TableCell sx={{ maxWidth: 240 }}>
                                        {b.bookerName}
                                        <Typography
                                            variant='body2'
                                            color='text.secondary'
                                            sx={{ overflowWrap: 'anywhere' }}
                                        >
                                            {b.bookerEmail}
                                        </Typography>
                                    </TableCell>
                                    <TableCell
                                        align='right'
                                        sx={{
                                            whiteSpace: 'nowrap',
                                            fontVariantNumeric: 'tabular-nums',
                                        }}
                                    >
                                        {b.totalAmount === 0
                                            ? 'Free'
                                            : formatMoney(b.totalAmount, b.currencyCode)}
                                        <Typography variant='body2' color='text.secondary'>
                                            {b.places === 1 ? '1 place' : `${b.places} places`}
                                        </Typography>
                                    </TableCell>
                                    <TableCell>
                                        <StatusChip look={bookingStatusLooks[b.status]} />
                                    </TableCell>
                                    <TableCell sx={{ whiteSpace: 'nowrap' }}>
                                        {formatInstant(b.createdAtUtc)}
                                    </TableCell>
                                </TableRow>
                            ))}
                        </TableBody>
                    </Table>
                )}
            </ListFrame>
        </Stack>
    );
};

export default BookingsPage;
