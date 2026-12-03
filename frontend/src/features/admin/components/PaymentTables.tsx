import {
    Table,
    TableBody,
    TableCell,
    TableContainer,
    TableHead,
    TableRow,
    Typography,
} from '@mui/material';
import { TextLink } from '~components/TextLink/TextLink';
import React from 'react';
import { formatMoney } from '~features/organizer/helpers/money';
import { formatInstant } from '../helpers/format';
import { actorLabels, paymentStatusLooks, refundStatusLooks } from '../helpers/labels';
import type { AdminPayment, AdminRefund } from '../types';
import { StatusChip } from './AdminParts';

const framed = { border: 1, borderColor: 'divider', borderRadius: 2, overflowX: 'auto' } as const;
const numeric = { whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' } as const;

/** Payments in a compact table; used by a booking's page and the monitor. */
export const PaymentTable: React.FC<{
    payments: AdminPayment[];
    label: string;
    showBooking?: boolean;
}> = ({ payments, label, showBooking = false }) => (
    <TableContainer sx={framed}>
        <Table size='small' aria-label={label} sx={{ minWidth: 640 }}>
            <TableHead>
                <TableRow>
                    <TableCell>Payment</TableCell>
                    {showBooking ? <TableCell>Booking</TableCell> : null}
                    <TableCell align='right'>Amount</TableCell>
                    <TableCell>Status</TableCell>
                    <TableCell>Started</TableCell>
                </TableRow>
            </TableHead>
            <TableBody>
                {payments.map((p) => (
                    <TableRow key={p.id} hover>
                        <TableCell>
                            <TextLink
                                to='/admin/payments/$paymentId'
                                params={{ paymentId: p.id }}
                                sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}
                            >
                                {p.reference}
                            </TextLink>
                            <Typography variant='body2' color='text.secondary'>
                                {p.provider}
                            </Typography>
                        </TableCell>
                        {showBooking ? (
                            <TableCell>
                                <TextLink
                                    to='/admin/bookings/$bookingId'
                                    params={{ bookingId: p.bookingId }}
                                    sx={{ whiteSpace: 'nowrap' }}
                                >
                                    {p.bookingNumber}
                                </TextLink>
                                <Typography
                                    variant='body2'
                                    color='text.secondary'
                                    sx={{ overflowWrap: 'anywhere' }}
                                >
                                    {p.payerEmail}
                                </Typography>
                            </TableCell>
                        ) : null}
                        <TableCell align='right' sx={numeric}>
                            {formatMoney(p.amount, p.currencyCode)}
                            {p.refundedAmount > 0 ? (
                                <Typography variant='body2' color='text.secondary'>
                                    {formatMoney(p.refundedAmount, p.currencyCode)} refunded
                                </Typography>
                            ) : null}
                        </TableCell>
                        <TableCell>
                            <StatusChip look={paymentStatusLooks[p.status]} />
                            {p.failureMessage ? (
                                <Typography variant='body2' color='text.secondary' sx={{ mt: 0.5 }}>
                                    {p.failureMessage}
                                </Typography>
                            ) : null}
                        </TableCell>
                        <TableCell sx={{ whiteSpace: 'nowrap' }}>
                            {formatInstant(p.createdAtUtc)}
                        </TableCell>
                    </TableRow>
                ))}
            </TableBody>
        </Table>
    </TableContainer>
);

/** Refunds with who asked, why, and where they stand. */
export const RefundTable: React.FC<{
    refunds: AdminRefund[];
    label: string;
    linkPayment?: boolean;
}> = ({ refunds, label, linkPayment = false }) => (
    <TableContainer sx={framed}>
        <Table size='small' aria-label={label} sx={{ minWidth: 640 }}>
            <TableHead>
                <TableRow>
                    <TableCell align='right'>Amount</TableCell>
                    <TableCell>Status</TableCell>
                    <TableCell>Reason</TableCell>
                    <TableCell>Requested</TableCell>
                </TableRow>
            </TableHead>
            <TableBody>
                {refunds.map((r) => (
                    <TableRow key={r.id}>
                        <TableCell align='right' sx={numeric}>
                            {linkPayment ? (
                                <TextLink
                                    to='/admin/payments/$paymentId'
                                    params={{ paymentId: r.paymentId }}
                                >
                                    {formatMoney(r.amount, r.currencyCode)}
                                </TextLink>
                            ) : (
                                formatMoney(r.amount, r.currencyCode)
                            )}
                        </TableCell>
                        <TableCell>
                            <StatusChip look={refundStatusLooks[r.status]} />
                            {r.failureMessage ? (
                                <Typography variant='body2' color='text.secondary' sx={{ mt: 0.5 }}>
                                    {r.failureMessage}
                                </Typography>
                            ) : null}
                        </TableCell>
                        <TableCell sx={{ maxWidth: 280 }}>
                            {r.reason}
                            <Typography variant='body2' color='text.secondary'>
                                Asked by {actorLabels[r.requestedBy]}
                            </Typography>
                        </TableCell>
                        <TableCell sx={{ whiteSpace: 'nowrap' }}>
                            {formatInstant(r.requestedAtUtc)}
                            {r.completedAtUtc ? (
                                <Typography variant='body2' color='text.secondary'>
                                    Done {formatInstant(r.completedAtUtc)}
                                </Typography>
                            ) : null}
                        </TableCell>
                    </TableRow>
                ))}
            </TableBody>
        </Table>
    </TableContainer>
);
