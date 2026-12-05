import {
    Alert,
    Button,
    Stack,
    Table,
    TableBody,
    TableCell,
    TableHead,
    TableRow,
    Typography,
} from '@mui/material';
import { useSuspenseQuery } from '@tanstack/react-query';
import { TextLink } from '~components/TextLink/TextLink';
import { ScrollTable } from '~components/ScrollTable/ScrollTable';
import React, { useState } from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { formatMoney } from '~features/organizer/helpers/money';
import { moneyReceived } from '~features/payments/helpers/payments';
import { refundBlocker } from '../helpers/payments';
import { adminApi, adminKeys } from '../api/adminApi';
import { formatInstant } from '../helpers/format';
import { bookingStatusLooks, paymentStatusLooks } from '../helpers/labels';
import { AdminPageHeader, BackLink, FactList, Section, StatusChip } from './AdminParts';
import { RefundTable } from './PaymentTables';
import { RefundDialog } from './RefundDialog';

const framed = { border: 1, borderColor: 'divider', borderRadius: 2, overflowX: 'auto' } as const;

const PaymentDetail: React.FC<{ paymentId: string }> = ({ paymentId }) => {
    const { data } = useSuspenseQuery({
        queryKey: adminKeys.payment(paymentId),
        queryFn: () => adminApi.getPayment(paymentId),
    });
    const [refunding, setRefunding] = useState(false);
    const { payment } = data;
    const blocker = refundBlocker(payment);

    return (
        <Stack spacing={4}>
            <AdminPageHeader
                back={<BackLink to='/admin/payments'>All payments</BackLink>}
                title={`Payment ${payment.reference}`}
                actions={
                    blocker ? null : (
                        <Button variant='contained' onClick={() => setRefunding(true)}>
                            Refund
                        </Button>
                    )
                }
            />
            {payment.status === 'ReconciliationRequired' ? (
                <Alert severity='error'>
                    The provider's record and ours disagree. Check with {payment.provider}, then
                    refund the payer or settle it with the provider directly.
                </Alert>
            ) : null}
            {blocker && moneyReceived(payment.status) ? (
                <Alert severity='info'>{blocker}</Alert>
            ) : null}
            <FactList
                facts={[
                    ['Status', <StatusChip key='s' look={paymentStatusLooks[payment.status]} />],
                    [
                        'Amount',
                        `${formatMoney(payment.amount, payment.currencyCode)}${payment.refundedAmount > 0 ? `, ${formatMoney(payment.refundedAmount, payment.currencyCode)} refunded` : ''}`,
                    ],
                    [
                        'Booking',
                        <span key='b'>
                            <TextLink
                                to='/admin/bookings/$bookingId'
                                params={{ bookingId: payment.bookingId }}
                            >
                                {payment.bookingNumber}
                            </TextLink>{' '}
                            ({bookingStatusLooks[payment.bookingStatus].label.toLowerCase()}),{' '}
                            {payment.eventTitle}
                        </span>,
                    ],
                    ['Payer', payment.payerEmail],
                    ['Provider', payment.provider],
                    ["Provider's transaction ID", payment.providerTransactionId ?? 'None yet'],
                    ['Started', formatInstant(payment.createdAtUtc)],
                    [
                        'Verified',
                        payment.verifiedAtUtc ? formatInstant(payment.verifiedAtUtc) : 'Not yet',
                    ],
                    ['Last checked with the provider', formatInstant(payment.lastCheckedAtUtc)],
                    ...(payment.failureMessage
                        ? [
                              [
                                  'Problem',
                                  `${payment.failureMessage}${payment.failureCode ? ` (${payment.failureCode})` : ''}`,
                              ] as [string, React.ReactNode],
                          ]
                        : []),
                ]}
            />

            <Section title='Refunds'>
                {data.refunds.length === 0 ? (
                    <Typography color='text.secondary'>No refunds.</Typography>
                ) : (
                    <RefundTable refunds={data.refunds} label='Refunds' />
                )}
            </Section>

            <Section title='Trips to the provider'>
                <ScrollTable label='Trips to the provider' sx={framed}>
                    <Table size='small' aria-label='Trips to the provider' sx={{ minWidth: 520 }}>
                        <TableHead>
                            <TableRow>
                                <TableCell>Attempt</TableCell>
                                <TableCell>Outcome</TableCell>
                                <TableCell>Provider's reference</TableCell>
                                <TableCell>When</TableCell>
                            </TableRow>
                        </TableHead>
                        <TableBody>
                            {data.attempts.map((a) => (
                                <TableRow key={a.number}>
                                    <TableCell>{a.number}</TableCell>
                                    <TableCell>{a.status}</TableCell>
                                    <TableCell sx={{ overflowWrap: 'anywhere' }}>
                                        {a.providerResponseReference ?? '—'}
                                    </TableCell>
                                    <TableCell sx={{ whiteSpace: 'nowrap' }}>
                                        {formatInstant(a.createdAtUtc)}
                                    </TableCell>
                                </TableRow>
                            ))}
                        </TableBody>
                    </Table>
                </ScrollTable>
            </Section>

            <Section title='Messages from the provider'>
                {data.callbacks.length === 0 ? (
                    <Typography color='text.secondary'>
                        None. The payment was checked with the provider directly.
                    </Typography>
                ) : (
                    <ScrollTable label='Messages from the provider' sx={framed}>
                        <Table
                            size='small'
                            aria-label='Messages from the provider'
                            sx={{ minWidth: 520 }}
                        >
                            <TableHead>
                                <TableRow>
                                    <TableCell>Received</TableCell>
                                    <TableCell>Handled as</TableCell>
                                    <TableCell>Note</TableCell>
                                </TableRow>
                            </TableHead>
                            <TableBody>
                                {data.callbacks.map((c, i) => (
                                    <TableRow key={`${c.receivedAtUtc}-${i}`}>
                                        <TableCell sx={{ whiteSpace: 'nowrap' }}>
                                            {formatInstant(c.receivedAtUtc)}
                                        </TableCell>
                                        <TableCell>{c.status}</TableCell>
                                        <TableCell sx={{ overflowWrap: 'anywhere' }}>
                                            {c.failureReason ?? c.externalEventId ?? '—'}
                                        </TableCell>
                                    </TableRow>
                                ))}
                            </TableBody>
                        </Table>
                    </ScrollTable>
                )}
            </Section>
            {refunding ? (
                <RefundDialog payment={payment} onClose={() => setRefunding(false)} />
            ) : null}
        </Stack>
    );
};

/** One payment: its trips to the provider, the provider's messages, and refunds. */
export const PaymentDetailPage: React.FC<{ paymentId: string }> = ({ paymentId }) => (
    <QueryErrorBoundary fallbackTitle='Could not load this payment.'>
        <SuspenseLoader minHeight={320} label='Loading the payment'>
            <PaymentDetail paymentId={paymentId} />
        </SuspenseLoader>
    </QueryErrorBoundary>
);

export default PaymentDetailPage;
