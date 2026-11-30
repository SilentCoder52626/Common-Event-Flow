import { Box, Divider, Stack, Typography } from '@mui/material';
import React from 'react';
import { formatMoney } from '~features/organizer/helpers/money';
import type { Quote } from '../types';

const Row: React.FC<{ label: string; amount: string; strong?: boolean }> = ({
    label,
    amount,
    strong = false,
}) => (
    <Stack direction='row' justifyContent='space-between' spacing={2}>
        <Typography
            variant={strong ? 'subtitle1' : 'body2'}
            sx={{ fontWeight: strong ? 700 : 400 }}
        >
            {label}
        </Typography>
        <Typography
            variant={strong ? 'subtitle1' : 'body2'}
            sx={{
                fontWeight: strong ? 700 : 400,
                fontVariantNumeric: 'tabular-nums',
                whiteSpace: 'nowrap',
            }}
        >
            {amount}
        </Typography>
    </Stack>
);

/** Prices as the server worked them out (FR-BKG-03): lines, then fee, tax and the total to pay. */
export const OrderSummary: React.FC<{ quote: Quote }> = ({ quote }) => {
    const money = (n: number): string => (n === 0 ? 'Free' : formatMoney(n, quote.currencyCode));
    return (
        <Stack spacing={1.25}>
            <Box component='ul' sx={{ p: 0, m: 0 }} aria-label='What you are booking'>
                {quote.lines.map((l) => (
                    <Stack
                        component='li'
                        key={`${l.ticketTypeId}.${l.eventSlotId}`}
                        direction='row'
                        justifyContent='space-between'
                        spacing={2}
                        sx={{ listStyle: 'none', py: 0.5 }}
                    >
                        <Box>
                            <Typography>{l.description}</Typography>
                            <Typography variant='body2' color='text.secondary'>
                                {l.quantity} × {money(l.unitPrice)}
                            </Typography>
                        </Box>
                        <Typography
                            sx={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}
                        >
                            {money(l.lineTotal)}
                        </Typography>
                    </Stack>
                ))}
            </Box>
            <Divider />
            {quote.discount ? (
                <Row
                    label={quote.discount.description}
                    amount={`−${formatMoney(quote.discount.amount, quote.currencyCode)}`}
                />
            ) : null}
            {quote.feeAmount > 0 ? (
                <Row
                    label='Booking fee'
                    amount={formatMoney(quote.feeAmount, quote.currencyCode)}
                />
            ) : null}
            {quote.taxAmount > 0 ? (
                <Row label='Tax' amount={formatMoney(quote.taxAmount, quote.currencyCode)} />
            ) : null}
            <Row label='Total' amount={money(quote.totalAmount)} strong />
        </Stack>
    );
};

export default OrderSummary;
