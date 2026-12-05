import {
    Box,
    Stack,
    Table,
    TableBody,
    TableCell,
    TableFooter,
    TableHead,
    TableRow,
    Typography,
} from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { TextLink } from '~components/TextLink/TextLink';
import { ScrollTable } from '~components/ScrollTable/ScrollTable';
import React from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { formatMoney } from '~features/organizer/helpers/money';
import { adminApi, adminKeys } from '../api/adminApi';
import { formatInstant } from '../helpers/format';
import { actorLabels, bookingStatusLooks } from '../helpers/labels';
import { AdminPageHeader, BackLink, FactList, Section, StatusChip } from './AdminParts';
import { PaymentTable, RefundTable } from './PaymentTables';

const framed = { border: 1, borderColor: 'divider', borderRadius: 2, overflowX: 'auto' } as const;
const numeric = { whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' } as const;

const BookingDetail: React.FC<{ bookingId: string }> = ({ bookingId }) => {
    const { data } = useSuspenseQuery({
        queryKey: adminKeys.booking(bookingId),
        queryFn: () => adminApi.getBooking(bookingId),
    });
    const { booking } = data;
    const money = (amount: number): string => formatMoney(amount, booking.currencyCode);
    const charges: [string, number][] = [
        ['Subtotal', data.subtotal],
        ...(data.discountAmount > 0
            ? [['Discount', -data.discountAmount] as [string, number]]
            : []),
        ...(data.feeAmount > 0 ? [['Fee', data.feeAmount] as [string, number]] : []),
        ...(data.taxAmount > 0 ? [['Tax', data.taxAmount] as [string, number]] : []),
    ];

    return (
        <Stack spacing={4}>
            <AdminPageHeader
                back={<BackLink to='/admin/bookings'>All bookings</BackLink>}
                title={`Booking ${booking.number}`}
            />
            <FactList
                facts={[
                    ['Status', <StatusChip key='s' look={bookingStatusLooks[booking.status]} />],
                    ['Event', booking.eventTitle],
                    [
                        'Booked by',
                        <span key='u'>
                            <TextLink to='/admin/users/$userId' params={{ userId: booking.userId }}>
                                {booking.bookerName}
                            </TextLink>
                            , {booking.bookerEmail}
                        </span>,
                    ],
                    ['Booked', formatInstant(booking.createdAtUtc)],
                    ...(data.confirmedAtUtc
                        ? [
                              ['Confirmed', formatInstant(data.confirmedAtUtc)] as [
                                  string,
                                  React.ReactNode,
                              ],
                          ]
                        : []),
                    ...(booking.status === 'PendingPayment' && booking.expiresAtUtc
                        ? [
                              ['Held until', formatInstant(booking.expiresAtUtc)] as [
                                  string,
                                  React.ReactNode,
                              ],
                          ]
                        : []),
                    ...(data.cancelledAtUtc
                        ? [
                              [
                                  'Cancelled',
                                  `${formatInstant(data.cancelledAtUtc)}${data.cancelledBy ? ` by ${actorLabels[data.cancelledBy]}` : ''}${data.cancellationReason ? `: ${data.cancellationReason}` : ''}`,
                              ] as [string, React.ReactNode],
                          ]
                        : []),
                ]}
            />

            <Section title='What was booked'>
                <ScrollTable label='What was booked' sx={framed}>
                    <Table size='small' aria-label='What was booked' sx={{ minWidth: 480 }}>
                        <TableHead>
                            <TableRow>
                                <TableCell>Item</TableCell>
                                <TableCell align='right'>Places</TableCell>
                                <TableCell align='right'>Each</TableCell>
                                <TableCell align='right'>Total</TableCell>
                            </TableRow>
                        </TableHead>
                        <TableBody>
                            {data.lines.map((l, i) => (
                                <TableRow key={`${l.description}-${i}`}>
                                    <TableCell>{l.description}</TableCell>
                                    <TableCell align='right' sx={numeric}>
                                        {l.quantity}
                                    </TableCell>
                                    <TableCell align='right' sx={numeric}>
                                        {money(l.unitPrice)}
                                    </TableCell>
                                    <TableCell align='right' sx={numeric}>
                                        {money(l.lineTotal)}
                                    </TableCell>
                                </TableRow>
                            ))}
                        </TableBody>
                        <TableFooter>
                            {charges.length > 1 // a subtotal is worth showing only when something was added to it
                                ? charges.map(([label, amount]) => (
                                      <TableRow key={label}>
                                          <TableCell colSpan={3} align='right'>
                                              {label}
                                          </TableCell>
                                          <TableCell align='right' sx={numeric}>
                                              {money(amount)}
                                          </TableCell>
                                      </TableRow>
                                  ))
                                : null}
                            <TableRow>
                                <TableCell
                                    colSpan={3}
                                    align='right'
                                    sx={{ fontWeight: 600, color: 'text.primary' }}
                                >
                                    Total
                                </TableCell>
                                <TableCell
                                    align='right'
                                    sx={{ ...numeric, fontWeight: 600, color: 'text.primary' }}
                                >
                                    {booking.totalAmount === 0
                                        ? 'Free'
                                        : money(booking.totalAmount)}
                                </TableCell>
                            </TableRow>
                        </TableFooter>
                    </Table>
                </ScrollTable>
            </Section>

            <Section title='Attendees'>
                <ScrollTable label='Attendees' sx={framed}>
                    <Table size='small' aria-label='Attendees' sx={{ minWidth: 560 }}>
                        <TableHead>
                            <TableRow>
                                <TableCell>Attendee</TableCell>
                                <TableCell>Ticket</TableCell>
                                <TableCell>Checked in</TableCell>
                            </TableRow>
                        </TableHead>
                        <TableBody>
                            {data.attendees.map((a) => (
                                <TableRow key={a.id}>
                                    <TableCell>
                                        {a.fullName}
                                        <Typography
                                            variant='body2'
                                            color='text.secondary'
                                            sx={{ overflowWrap: 'anywhere' }}
                                        >
                                            {a.email}
                                        </Typography>
                                    </TableCell>
                                    <TableCell sx={numeric}>
                                        {a.ticketCode ?? 'Not issued'}
                                        {a.ticketStatus === 'Void' ? ' (cancelled)' : ''}
                                    </TableCell>
                                    <TableCell>
                                        {a.checkedInAtUtc
                                            ? formatInstant(a.checkedInAtUtc)
                                            : 'Not yet'}
                                    </TableCell>
                                </TableRow>
                            ))}
                        </TableBody>
                    </Table>
                </ScrollTable>
            </Section>

            <Section title='Payments'>
                {data.payments.length === 0 ? (
                    <Typography color='text.secondary'>
                        {booking.totalAmount === 0
                            ? 'Free booking: nothing to pay.'
                            : 'No payment started yet.'}
                    </Typography>
                ) : (
                    <PaymentTable payments={data.payments} label='Payments' />
                )}
            </Section>

            {data.refunds.length > 0 ? (
                <Section title='Refunds'>
                    <RefundTable refunds={data.refunds} label='Refunds' linkPayment />
                </Section>
            ) : null}

            <Section title='History'>
                <Stack component='ol' spacing={1.5} sx={{ m: 0, pl: 0, listStyle: 'none' }}>
                    {data.history.map((h, i) => (
                        <Box
                            component='li'
                            key={`${h.atUtc}-${i}`}
                            sx={{ borderLeft: 2, borderColor: 'divider', pl: 2 }}
                        >
                            <Typography>
                                {h.from
                                    ? `${bookingStatusLooks[h.from].label} to ${bookingStatusLooks[h.to].label.toLowerCase()}`
                                    : bookingStatusLooks[h.to].label}
                            </Typography>
                            <Typography variant='body2' color='text.secondary'>
                                {formatInstant(h.atUtc)}, by {actorLabels[h.actor]}
                                {h.reason ? `: ${h.reason}` : ''}
                            </Typography>
                        </Box>
                    ))}
                </Stack>
            </Section>
        </Stack>
    );
};

/** One booking with everything about it, for support (FR-ADM-05). */
export const BookingDetailPage: React.FC<{ bookingId: string }> = ({ bookingId }) => (
    <QueryErrorBoundary fallbackTitle='Could not load this booking.'>
        <SuspenseLoader minHeight={320} label='Loading the booking'>
            <BookingDetail bookingId={bookingId} />
        </SuspenseLoader>
    </QueryErrorBoundary>
);

export default BookingDetailPage;
