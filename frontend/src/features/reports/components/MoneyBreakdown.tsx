import { Box, Stack, Typography } from '@mui/material';
import React from 'react';
import { formatMoney } from '~features/organizer/helpers/money';
import type { MoneySummary } from '../types';

/**
 * Every money figure with what it means (FR-DASH-09), so booking value, money received, refunds,
 * fees and net are never confused.
 */
export const MoneyBreakdown: React.FC<{ money: MoneySummary }> = ({ money: m }) => {
    const money = (n: number): string => formatMoney(n, m.currencyCode);
    const rows: [string, string, string][] = [
        ['Booking value', money(m.bookingValue), 'What the confirmed bookings are worth now.'],
        [
            'Payments received',
            money(m.paymentsReceived),
            `Money that came in (${m.paymentCount} ${m.paymentCount === 1 ? 'payment' : 'payments'}), including for bookings cancelled since.`,
        ],
        ['Refunded', `−${money(m.refunded)}`, 'Money given back so far.'],
        ['Platform fees', `−${money(m.fees)}`, 'The platform’s share of the money kept.'],
    ];
    return (
        <Stack component='dl' spacing={1.25} sx={{ m: 0 }}>
            {rows.map(([label, value, help]) => (
                <Box
                    key={label}
                    sx={{ display: 'grid', gridTemplateColumns: '1fr auto', columnGap: 2 }}
                >
                    <Typography component='dt' sx={{ fontWeight: 600 }}>
                        {label}
                    </Typography>
                    <Typography
                        component='dd'
                        sx={{ m: 0, textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}
                    >
                        {value}
                    </Typography>
                    <Typography
                        component='dd'
                        variant='body2'
                        color='text.secondary'
                        sx={{ m: 0, gridColumn: '1 / -1' }}
                    >
                        {help}
                    </Typography>
                </Box>
            ))}
            {/* The rule above Net is a border: a <dl> may hold only dt/dd groups. */}
            <Box
                sx={{
                    display: 'grid',
                    gridTemplateColumns: '1fr auto',
                    columnGap: 2,
                    borderTop: 1,
                    borderColor: 'divider',
                    pt: 1.25,
                }}
            >
                <Typography component='dt' sx={{ fontWeight: 700 }}>
                    Net
                </Typography>
                <Typography
                    component='dd'
                    sx={{
                        m: 0,
                        fontWeight: 700,
                        textAlign: 'right',
                        fontVariantNumeric: 'tabular-nums',
                    }}
                >
                    {money(m.net)}
                </Typography>
                <Typography
                    component='dd'
                    variant='body2'
                    color='text.secondary'
                    sx={{ m: 0, gridColumn: '1 / -1' }}
                >
                    Received, less refunds and fees.
                    {m.refundsInProgress > 0
                        ? ` A further ${money(m.refundsInProgress)} is being refunded.`
                        : ''}
                </Typography>
            </Box>
        </Stack>
    );
};

export default MoneyBreakdown;
