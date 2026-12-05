import { Box, Table, TableBody, TableCell, TableHead, TableRow, Typography } from '@mui/material';
import { ScrollTable } from '~components/ScrollTable/ScrollTable';
import React from 'react';
import { formatMoney } from '~features/organizer/helpers/money';
import type { InventorySales } from '../types';

interface SalesTableProps {
    label: string;
    rows: (InventorySales & { id: string; total: number; detail?: string })[];
    currencyCode: string | null;
}

/** A thin meter: sold, then held, out of the total. The numbers beside it say the same in words. */
const Meter: React.FC<{ sold: number; held: number; total: number }> = ({ sold, held, total }) => {
    const pct = (n: number): string => `${total > 0 ? Math.min(100, (n / total) * 100) : 0}%`;
    return (
        <Box
            aria-hidden
            sx={{
                display: 'flex',
                gap: '2px',
                height: 8,
                borderRadius: 4,
                overflow: 'hidden',
                bgcolor: 'action.hover',
                minWidth: 80,
            }}
        >
            <Box sx={{ width: pct(sold), bgcolor: 'primary.main' }} />
            <Box sx={{ width: pct(held), bgcolor: 'primary.light', opacity: 0.6 }} />
        </Box>
    );
};

/** Sales by ticket type or by session (FR-DASH-03). */
export const SalesTable: React.FC<SalesTableProps> = ({ label, rows, currencyCode }) => (
    <ScrollTable label={label}>
        <Table size='small' aria-label={label}>
            <TableHead>
                <TableRow>
                    <TableCell>Name</TableCell>
                    <TableCell align='right'>Sold</TableCell>
                    <TableCell align='right'>Held</TableCell>
                    <TableCell align='right'>Left</TableCell>
                    <TableCell sx={{ display: { xs: 'none', sm: 'table-cell' }, width: '22%' }}>
                        Filled
                    </TableCell>
                    <TableCell align='right'>Sales</TableCell>
                </TableRow>
            </TableHead>
            <TableBody>
                {rows.map((r) => (
                    <TableRow key={r.id}>
                        <TableCell>
                            <Typography sx={{ fontWeight: 600 }}>{r.name}</Typography>
                            {r.detail ? (
                                <Typography variant='body2' color='text.secondary'>
                                    {r.detail}
                                </Typography>
                            ) : null}
                        </TableCell>
                        <TableCell align='right' sx={{ fontVariantNumeric: 'tabular-nums' }}>
                            {r.confirmed}
                        </TableCell>
                        <TableCell align='right' sx={{ fontVariantNumeric: 'tabular-nums' }}>
                            {r.held}
                        </TableCell>
                        <TableCell align='right' sx={{ fontVariantNumeric: 'tabular-nums' }}>
                            {r.remaining}
                        </TableCell>
                        <TableCell sx={{ display: { xs: 'none', sm: 'table-cell' } }}>
                            <Meter sold={r.confirmed} held={r.held} total={r.total} />
                        </TableCell>
                        <TableCell
                            align='right'
                            sx={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}
                        >
                            {r.salesValue === 0 || !currencyCode
                                ? '—'
                                : formatMoney(r.salesValue, currencyCode)}
                        </TableCell>
                    </TableRow>
                ))}
            </TableBody>
        </Table>
    </ScrollTable>
);

export default SalesTable;
