import { MenuItem, Stack, TextField } from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import React, { useState } from 'react';
import type { PaymentStatus } from '~features/payments/types';
import { adminApi, adminKeys } from '../api/adminApi';
import { counted } from '../helpers/format';
import { paymentStatuses, paymentStatusLooks } from '../helpers/labels';
import { knownProviders } from '../helpers/payments';
import type { PaymentQuery } from '../types';
import { AdminPageHeader, FilterBar, ListFrame } from './AdminParts';
import { PaymentTable } from './PaymentTables';

interface PaymentsPageProps {
    query: PaymentQuery;
    page: number;
    onNavigate: (query: PaymentQuery, page: number) => void;
}

/** Find any payment, by our reference, the provider's, the booking or the payer (FR-ADM-05). */
export const PaymentsPage: React.FC<PaymentsPageProps> = ({ query, page, onNavigate }) => {
    const [text, setText] = useState(query.search ?? '');
    const list = useQuery({
        queryKey: adminKeys.payments(query, page),
        queryFn: () => adminApi.listPayments(query, page),
        placeholderData: keepPreviousData,
    });
    const filtered = !!query.search || !!query.status || !!query.provider;

    return (
        <Stack spacing={3}>
            <AdminPageHeader
                title='Payments'
                description="Search by our payment reference or the provider's transaction ID (exact), a booking number, or the payer's email."
            />
            <FilterBar
                label='Reference, transaction ID, booking or email'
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
                                status: (e.target.value || undefined) as PaymentStatus | undefined,
                            },
                            1,
                        )
                    }
                    sx={{ minWidth: 190 }}
                >
                    <MenuItem value=''>Any status</MenuItem>
                    {paymentStatuses.map((s) => (
                        <MenuItem key={s} value={s}>
                            {paymentStatusLooks[s].label}
                        </MenuItem>
                    ))}
                </TextField>
                <TextField
                    select
                    size='small'
                    label='Provider'
                    value={query.provider ?? ''}
                    onChange={(e) =>
                        onNavigate({ ...query, provider: e.target.value || undefined }, 1)
                    }
                    sx={{ minWidth: 170 }}
                >
                    <MenuItem value=''>Any provider</MenuItem>
                    {knownProviders.map((p) => (
                        <MenuItem key={p.code} value={p.code}>
                            {p.name}
                        </MenuItem>
                    ))}
                </TextField>
            </FilterBar>
            <ListFrame
                query={list}
                count={counted('payment', 'payments')}
                noMatch='No payment matches these filters. References must match exactly.'
                empty='No payments yet.'
                filtered={filtered}
                onPage={(next) => onNavigate(query, next)}
            >
                {(payments) => <PaymentTable payments={payments} label='Payments' showBooking />}
            </ListFrame>
        </Stack>
    );
};

export default PaymentsPage;
