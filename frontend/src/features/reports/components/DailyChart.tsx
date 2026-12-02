import {
    Box,
    Button,
    Stack,
    Table,
    TableBody,
    TableCell,
    TableHead,
    TableRow,
    Tooltip,
    Typography,
} from '@mui/material';
import React, { useMemo, useState } from 'react';
import { dailySeries, maxDays, niceMax, shortDay } from '../helpers/daily';
import type { DailySales } from '../types';

const plotHeight = 160;

/**
 * Places booked per day (bookings still confirmed), by the day they were booked in the event's
 * time zone.
 * A single series: no legend box, the heading names it. Hover shows a day's numbers; "Show as
 * table" gives every value without hovering.
 */
export const DailyChart: React.FC<{ daily: DailySales[]; emptyText?: string }> = ({
    daily,
    emptyText = 'No confirmed bookings yet. Bookings per day show up here.',
}) => {
    const [asTable, setAsTable] = useState(false);
    const days = useMemo(() => dailySeries(daily), [daily]);
    if (days.length === 0) {
        return <Typography color='text.secondary'>{emptyText}</Typography>;
    }
    const top = niceMax(Math.max(...days.map((d) => d.places)));
    const busiest = days.reduce((a, b) => (b.places > a.places ? b : a));
    const first = days[0];
    const last = days[days.length - 1];
    const summary = `Places booked per day, ${shortDay(first?.date ?? '')} to ${shortDay(last?.date ?? '')}. The busiest day was ${shortDay(busiest.date)} with ${busiest.places}.`;

    return (
        <Stack spacing={1.5}>
            {asTable ? (
                <Table size='small' aria-label='Places booked per day'>
                    <TableHead>
                        <TableRow>
                            <TableCell>Day</TableCell>
                            <TableCell align='right'>Places</TableCell>
                            <TableCell align='right'>Bookings</TableCell>
                        </TableRow>
                    </TableHead>
                    <TableBody>
                        {days
                            .filter((d) => d.places > 0)
                            .map((d) => (
                                <TableRow key={d.date}>
                                    <TableCell>{shortDay(d.date)}</TableCell>
                                    <TableCell
                                        align='right'
                                        sx={{ fontVariantNumeric: 'tabular-nums' }}
                                    >
                                        {d.places}
                                    </TableCell>
                                    <TableCell
                                        align='right'
                                        sx={{ fontVariantNumeric: 'tabular-nums' }}
                                    >
                                        {d.bookings}
                                    </TableCell>
                                </TableRow>
                            ))}
                    </TableBody>
                </Table>
            ) : (
                <Box
                    role='img'
                    aria-label={summary}
                    sx={{ display: 'grid', gridTemplateColumns: 'auto 1fr', columnGap: 1 }}
                >
                    {/* Y axis: 0, half and the top, as clean numbers. */}
                    <Box
                        aria-hidden
                        sx={{ position: 'relative', height: plotHeight, minWidth: 24 }}
                    >
                        {[top, top / 2, 0].map((tick) => (
                            <Typography
                                key={tick}
                                variant='caption'
                                color='text.secondary'
                                sx={{
                                    position: 'absolute',
                                    right: 0,
                                    top: `${(1 - tick / top) * 100}%`,
                                    transform: 'translateY(-50%)',
                                    fontVariantNumeric: 'tabular-nums',
                                }}
                            >
                                {Number.isInteger(tick) ? tick : ''}
                            </Typography>
                        ))}
                    </Box>
                    <Box sx={{ position: 'relative', height: plotHeight }}>
                        {[0, 0.5, 1].map((f) => (
                            <Box
                                key={f}
                                aria-hidden
                                sx={{
                                    position: 'absolute',
                                    left: 0,
                                    right: 0,
                                    top: `${f * 100}%`,
                                    borderTop: 1,
                                    borderColor: 'divider',
                                }}
                            />
                        ))}
                        <Box
                            sx={{
                                position: 'absolute',
                                inset: 0,
                                display: 'flex',
                                alignItems: 'flex-end',
                                gap: '2px',
                            }}
                        >
                            {days.map((d) => (
                                <Tooltip
                                    key={d.date}
                                    title={`${shortDay(d.date)}: ${d.places} ${d.places === 1 ? 'place' : 'places'}, ${d.bookings} ${d.bookings === 1 ? 'booking' : 'bookings'}`}
                                    placement='top'
                                    describeChild
                                >
                                    <Box
                                        sx={{
                                            flex: 1,
                                            height: '100%',
                                            display: 'flex',
                                            alignItems: 'flex-end',
                                            justifyContent: 'center',
                                            '&:hover > span': { opacity: 0.8 },
                                        }}
                                    >
                                        <Box
                                            component='span'
                                            data-testid='day-column'
                                            sx={{
                                                display: 'block',
                                                width: '100%',
                                                maxWidth: 24,
                                                height: `${(d.places / top) * 100}%`,
                                                minHeight: d.places > 0 ? 2 : 0,
                                                bgcolor: 'primary.main',
                                                borderRadius: '4px 4px 0 0',
                                            }}
                                        />
                                    </Box>
                                </Tooltip>
                            ))}
                        </Box>
                    </Box>
                    <Box />
                    <Stack direction='row' justifyContent='space-between' aria-hidden>
                        <Typography variant='caption' color='text.secondary'>
                            {shortDay(first?.date ?? '')}
                        </Typography>
                        {days.length > 1 ? (
                            <Typography variant='caption' color='text.secondary'>
                                {shortDay(last?.date ?? '')}
                            </Typography>
                        ) : null}
                    </Stack>
                </Box>
            )}
            <Stack direction='row' spacing={2} alignItems='center' flexWrap='wrap' useFlexGap>
                <Button size='small' onClick={() => setAsTable((t) => !t)}>
                    {asTable ? 'Show as chart' : 'Show as table'}
                </Button>
                {daily.length > 0 && days.length === maxDays ? (
                    <Typography variant='body2' color='text.secondary'>
                        The latest {maxDays} days.
                    </Typography>
                ) : null}
            </Stack>
        </Stack>
    );
};

export default DailyChart;
