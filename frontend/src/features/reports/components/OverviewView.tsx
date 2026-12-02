import { Alert, Box, CircularProgress, LinearProgress, Stack, Typography } from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import React from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { formatEventDateTime } from '~features/organizer/helpers/eventTime';
import { formatMoney } from '~features/organizer/helpers/money';
import { reportKeys, reportsApi } from '../api/reportsApi';
import type { EventSales, EventSummary, ReportFilter } from '../types';
import { DailyChart } from './DailyChart';
import { MoneyBreakdown } from './MoneyBreakdown';
import { ReportFilters } from './ReportFilters';
import { SalesTable } from './SalesTable';
import { StatTile } from './StatTile';

const Section: React.FC<{ title: string; children: React.ReactNode }> = ({ title, children }) => {
    const id = `report-${title.toLowerCase().replaceAll(' ', '-')}`;
    return (
        <Stack component='section' spacing={1.5} aria-labelledby={id}>
            <Typography id={id} variant='h5' component='h2'>
                {title}
            </Typography>
            {children}
        </Stack>
    );
};

const percent = (rate: number): string => `${Math.round(rate * 100)}%`;

const bookingsText = (n: number): string =>
    n === 1 ? '1 booking' : `${n.toLocaleString()} bookings`;

interface OverviewViewProps {
    eventId: string;
    filter: ReportFilter;
    onFilterChange: (filter: ReportFilter) => void;
}

/** The event at a glance (FR-DASH-02..04, 06, 09), narrowed by the filters (FR-DASH-07). */
export const OverviewView: React.FC<OverviewViewProps> = ({ eventId, filter, onFilterChange }) => {
    // A filter change keeps the current figures on screen, dimmed, until the new ones arrive.
    const summary = useQuery({
        queryKey: reportKeys.summary(eventId, filter),
        queryFn: () => reportsApi.summary(eventId, filter),
        placeholderData: keepPreviousData,
        refetchOnWindowFocus: true,
    });
    const sales = useQuery({
        queryKey: reportKeys.sales(eventId, filter),
        queryFn: () => reportsApi.sales(eventId, filter),
        placeholderData: keepPreviousData,
        refetchOnWindowFocus: true,
    });

    if (!summary.data || !sales.data) {
        const error = summary.error ?? sales.error;
        return error ? (
            <ApiErrorAlert error={error} />
        ) : (
            <Box sx={{ display: 'grid', placeItems: 'center', minHeight: 420 }}>
                <CircularProgress aria-label='Loading the overview' />
            </Box>
        );
    }
    const updating = summary.isPlaceholderData || sales.isPlaceholderData;

    return (
        <Stack spacing={3}>
            <ReportFilters
                filter={filter}
                timeZoneId={summary.data.timeZoneId}
                tickets={sales.data.tickets.map((t) => ({ id: t.ticketTypeId, label: t.name }))}
                sessions={sales.data.slots.map((x) => ({
                    id: x.slotId,
                    label: `${x.name}, ${formatEventDateTime(x.startsAt.utc, sales.data.timeZoneId)}`,
                }))}
                onChange={onFilterChange}
            />
            <ApiErrorAlert error={summary.error ?? sales.error} />
            <Box sx={{ position: 'relative' }}>
                {updating ? (
                    <LinearProgress
                        aria-label='Updating the figures'
                        sx={{ position: 'absolute', top: -12, left: 0, right: 0, height: 2 }}
                    />
                ) : null}
                <Box
                    aria-busy={updating}
                    sx={{ opacity: updating ? 0.6 : 1, transition: 'opacity 150ms ease' }}
                >
                    <Figures s={summary.data} sales={sales.data} />
                </Box>
            </Box>
        </Stack>
    );
};

const Figures: React.FC<{ s: EventSummary; sales: EventSales }> = ({ s, sales }) => {
    const main = s.money[0];
    const zone = s.timeZoneId;

    return (
        <Stack spacing={4}>
            {s.filtered ? (
                <Alert severity='info' role='status'>
                    {s.bookings.total === 0
                        ? 'No bookings match these filters.'
                        : `Showing the ${bookingsText(s.bookings.total)} that match the filters.`}{' '}
                    Capacity and places left are always for the whole event.
                </Alert>
            ) : null}
            <Box
                sx={{
                    display: 'grid',
                    gap: 2,
                    gridTemplateColumns: { xs: '1fr 1fr', md: 'repeat(4, minmax(0, 1fr))' },
                }}
            >
                <StatTile
                    label='Places sold'
                    value={s.places.confirmed.toLocaleString()}
                    detail={
                        s.places.capacity === null
                            ? `${s.places.held} held while unpaid`
                            : `of ${s.places.capacity.toLocaleString()}; ${s.places.remaining?.toLocaleString()} left`
                    }
                />
                <StatTile
                    label='Bookings'
                    value={s.bookings.confirmed.toLocaleString()}
                    detail={`${s.bookings.pendingPayment} awaiting payment, ${s.bookings.cancelled} cancelled`}
                />
                <StatTile
                    label='Net'
                    value={main ? formatMoney(main.net, main.currencyCode) : 'Free'}
                    detail={
                        main
                            ? `after ${formatMoney(main.refunded, main.currencyCode)} refunded`
                            : 'No payments for this event'
                    }
                />
                <StatTile
                    label='Checked in'
                    value={s.checkIns.checkedIn.toLocaleString()}
                    detail={`of ${s.checkIns.validTickets.toLocaleString()} tickets (${percent(s.checkIns.attendanceRate)})`}
                />
            </Box>

            <Box
                sx={{
                    display: 'grid',
                    gap: 4,
                    gridTemplateColumns: { xs: '1fr', md: 'minmax(0, 3fr) minmax(0, 2fr)' },
                    alignItems: 'start',
                }}
            >
                <Section title='Places booked per day'>
                    <DailyChart
                        daily={sales.daily}
                        emptyText={
                            s.filtered ? 'No confirmed bookings match these filters.' : undefined
                        }
                    />
                </Section>
                <Section title='Money'>
                    {s.money.length === 0 ? (
                        <Typography color='text.secondary'>
                            {s.filtered
                                ? 'No money has changed hands for these bookings.'
                                : 'No money has changed hands for this event.'}
                        </Typography>
                    ) : (
                        s.money.map((m) => <MoneyBreakdown key={m.currencyCode} money={m} />)
                    )}
                </Section>
            </Box>

            {sales.tickets.length > 0 ? (
                <Section title='Ticket types'>
                    <SalesTable
                        label='Sales by ticket type'
                        currencyCode={sales.tickets[0]?.currencyCode ?? null}
                        rows={sales.tickets.map((t) => ({
                            ...t,
                            id: t.ticketTypeId,
                            total: t.allocated,
                            detail: t.price === 0 ? 'Free' : formatMoney(t.price, t.currencyCode),
                        }))}
                    />
                </Section>
            ) : null}
            {sales.slots.length > 0 ? (
                <Section title='Sessions'>
                    <SalesTable
                        label='Sales by session'
                        currencyCode={main?.currencyCode ?? null}
                        rows={sales.slots.map((x) => ({
                            ...x,
                            id: x.slotId,
                            total: x.capacity,
                            detail: formatEventDateTime(x.startsAt.utc, zone),
                        }))}
                    />
                </Section>
            ) : null}

            <Typography variant='body2' color='text.secondary'>
                Figures as of {formatEventDateTime(s.generatedAtUtc, zone)}. Cancelled bookings no
                longer count as sold; money received for them still counts as received, and its
                refund as refunded.
            </Typography>
        </Stack>
    );
};

export default OverviewView;
