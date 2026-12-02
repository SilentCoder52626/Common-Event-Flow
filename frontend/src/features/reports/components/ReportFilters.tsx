import { Button, MenuItem, Stack, TextField } from '@mui/material';
import React, { useState } from 'react';
import { bookingStatusLabels } from '~features/bookings/helpers/bookingLabels';
import type { BookingStatus } from '~features/bookings/types';
import type { PaymentStatus } from '~features/payments/types';
import {
    bookingStatuses,
    type DateRange,
    isFiltered,
    paymentStatuses,
    paymentStatusLabels,
    rangeOf,
    rangeStart,
    todayIn,
} from '../helpers/filters';
import type { ReportFilter } from '../types';

export interface FilterOption {
    id: string;
    label: string;
}

interface ReportFiltersProps {
    filter: ReportFilter;
    timeZoneId: string;
    tickets: FilterOption[];
    sessions: FilterOption[];
    onChange: (filter: ReportFilter) => void;
}

const ranges: { value: DateRange; label: string }[] = [
    { value: 'any', label: 'Any time' },
    { value: 'last7', label: 'Last 7 days' },
    { value: 'last30', label: 'Last 30 days' },
    { value: 'custom', label: 'Choose dates' },
];

const fieldSx = { minWidth: { xs: '100%', sm: 180 }, flex: { xs: '1 1 100%', sm: '0 1 auto' } };

/** One row of filters above the overview (FR-DASH-07): when booked, what, and in which state. */
export const ReportFilters: React.FC<ReportFiltersProps> = ({
    filter,
    timeZoneId,
    tickets,
    sessions,
    onChange,
}) => {
    const today = todayIn(timeZoneId);
    const range = rangeOf(filter, today);
    // "Choose dates" with no date picked yet is still a choice: remember it until a preset is picked.
    const [choosing, setChoosing] = useState(range === 'custom');
    const shownRange: DateRange = choosing ? 'custom' : range;
    const set = (next: Partial<ReportFilter>): void => onChange({ ...filter, ...next });

    const pickRange = (next: DateRange): void => {
        setChoosing(next === 'custom');
        if (next === 'custom') return;
        set({
            from: next === 'any' ? undefined : rangeStart(next, today),
            to: undefined,
        });
    };

    return (
        <Stack
            role='search'
            aria-label='Filter the report'
            direction='row'
            spacing={1.5}
            useFlexGap
            flexWrap='wrap'
            alignItems='center'
        >
            <TextField
                select
                size='small'
                label='Booked'
                value={shownRange}
                onChange={(e) => pickRange(e.target.value as DateRange)}
                sx={fieldSx}
            >
                {ranges.map((r) => (
                    <MenuItem key={r.value} value={r.value}>
                        {r.label}
                    </MenuItem>
                ))}
            </TextField>
            {shownRange === 'custom' ? (
                <>
                    <TextField
                        type='date'
                        size='small'
                        label='From'
                        value={filter.from ?? ''}
                        onChange={(e) => set({ from: e.target.value || undefined })}
                        sx={fieldSx}
                        slotProps={{
                            inputLabel: { shrink: true },
                            htmlInput: { max: filter.to ?? today },
                        }}
                    />
                    <TextField
                        type='date'
                        size='small'
                        label='To'
                        value={filter.to ?? ''}
                        onChange={(e) => set({ to: e.target.value || undefined })}
                        sx={fieldSx}
                        slotProps={{
                            inputLabel: { shrink: true },
                            htmlInput: { min: filter.from },
                        }}
                    />
                </>
            ) : null}
            {tickets.length > 1 ? (
                <TextField
                    select
                    size='small'
                    label='Ticket type'
                    value={filter.ticketTypeId ?? ''}
                    onChange={(e) => set({ ticketTypeId: e.target.value || undefined })}
                    sx={fieldSx}
                >
                    <MenuItem value=''>Any ticket type</MenuItem>
                    {tickets.map((t) => (
                        <MenuItem key={t.id} value={t.id}>
                            {t.label}
                        </MenuItem>
                    ))}
                </TextField>
            ) : null}
            {sessions.length > 1 ? (
                <TextField
                    select
                    size='small'
                    label='Session'
                    value={filter.slotId ?? ''}
                    onChange={(e) => set({ slotId: e.target.value || undefined })}
                    sx={fieldSx}
                >
                    <MenuItem value=''>Any session</MenuItem>
                    {sessions.map((x) => (
                        <MenuItem key={x.id} value={x.id}>
                            {x.label}
                        </MenuItem>
                    ))}
                </TextField>
            ) : null}
            <TextField
                select
                size='small'
                label='Booking status'
                value={filter.bookingStatus ?? ''}
                onChange={(e) =>
                    set({
                        bookingStatus: (e.target.value || undefined) as BookingStatus | undefined,
                    })
                }
                sx={fieldSx}
            >
                <MenuItem value=''>Any status</MenuItem>
                {bookingStatuses.map((b) => (
                    <MenuItem key={b} value={b}>
                        {bookingStatusLabels[b]}
                    </MenuItem>
                ))}
            </TextField>
            <TextField
                select
                size='small'
                label='Payment'
                value={filter.paymentStatus ?? ''}
                onChange={(e) =>
                    set({
                        paymentStatus: (e.target.value || undefined) as PaymentStatus | undefined,
                    })
                }
                sx={fieldSx}
            >
                <MenuItem value=''>Any payment</MenuItem>
                {paymentStatuses.map((p) => (
                    <MenuItem key={p} value={p}>
                        {paymentStatusLabels[p]}
                    </MenuItem>
                ))}
            </TextField>
            {isFiltered(filter) || choosing ? (
                <Button
                    onClick={() => {
                        setChoosing(false);
                        onChange({});
                    }}
                >
                    Clear filters
                </Button>
            ) : null}
        </Stack>
    );
};

export default ReportFilters;
