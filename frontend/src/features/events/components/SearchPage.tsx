import SearchOffOutlined from '@mui/icons-material/SearchOffOutlined';
import TuneRounded from '@mui/icons-material/TuneRounded';
import {
    Badge,
    Box,
    Button,
    Checkbox,
    Chip,
    Drawer,
    FormControl,
    FormControlLabel,
    FormGroup,
    FormLabel,
    MenuItem,
    Pagination,
    Radio,
    RadioGroup,
    Stack,
    Switch,
    TextField,
    Typography,
} from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useNavigate } from '@tanstack/react-router';
import { EmptyState } from '~components/EmptyState/EmptyState';
import { PageHeader } from '~components/PageHeader/PageHeader';
import React, { useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { catalogApi, catalogQueryKeys } from '~features/catalog/api/catalogApi';
import { modeLabels } from '~features/organizer/helpers/eventLabels';
import { eventsApi, eventsQueryKeys } from '../api/eventsApi';
import {
    type DiscoverSearch,
    eventModes,
    filterCount,
    modesOf,
    toSearchQuery,
} from '../helpers/discoverSearch';
import { EventCardGrid, EventCardGridSkeleton } from './EventCardGrid';
import { EventSearchBox } from './EventSearchBox';

type Update = (change: Partial<DiscoverSearch>) => void;

/** City applies when the field is left or Enter is pressed, not on every keystroke. */
const CityFilter: React.FC<{ value: string | undefined; onApply: (city?: string) => void }> = ({
    value,
    onApply,
}) => {
    const [text, setText] = useState(value ?? '');
    const apply = () => {
        const city = text.trim() === '' ? undefined : text.trim();
        if (city !== value) onApply(city);
    };
    return (
        <TextField
            label='City'
            size='small'
            value={text}
            onChange={(e) => setText(e.target.value)}
            onBlur={apply}
            onKeyDown={(e) => {
                if (e.key === 'Enter') {
                    e.preventDefault();
                    apply();
                }
            }}
            slotProps={{ htmlInput: { maxLength: 100 } }}
        />
    );
};

const Filters: React.FC<{ search: DiscoverSearch; update: Update; clear: () => void }> = ({
    search,
    update,
    clear,
}) => {
    const categories = useQuery({
        queryKey: catalogQueryKeys.categories,
        queryFn: catalogApi.listCategories,
        staleTime: 30 * 60_000,
    });
    // No mode in the URL means every mode: all boxes start ticked.
    const selected = search.mode ? modesOf(search.mode) : eventModes;
    const toggleMode = (mode: (typeof eventModes)[number], on: boolean) => {
        const next = eventModes.filter((m) => (m === mode ? on : selected.includes(m)));
        if (next.length === 0) return; // at least one way to attend stays selected
        update({ mode: next.length < eventModes.length ? next.join(',') : undefined });
    };
    const count = filterCount(search);

    return (
        <Box component='aside' aria-label='Filters'>
            <Stack spacing={2.5}>
                <Stack direction='row' justifyContent='space-between' alignItems='center'>
                    <Typography variant='h6' component='h2'>
                        Filter events
                    </Typography>
                    {count > 0 ? (
                        <Button size='small' onClick={clear}>
                            Clear ({count})
                        </Button>
                    ) : null}
                </Stack>

                <TextField
                    select
                    label='Category'
                    size='small'
                    value={search.category ?? ''}
                    onChange={(e) => update({ category: e.target.value || undefined })}
                >
                    <MenuItem value=''>All categories</MenuItem>
                    {(categories.data ?? []).map((c) => (
                        <MenuItem key={c.id} value={c.slug}>
                            {c.name}
                        </MenuItem>
                    ))}
                </TextField>

                <Stack spacing={1.5}>
                    <TextField
                        type='date'
                        label='From'
                        size='small'
                        value={search.from ?? ''}
                        onChange={(e) => update({ from: e.target.value || undefined })}
                        slotProps={{ inputLabel: { shrink: true } }}
                    />
                    <TextField
                        type='date'
                        label='To'
                        size='small'
                        value={search.to ?? ''}
                        onChange={(e) => update({ to: e.target.value || undefined })}
                        slotProps={{
                            inputLabel: { shrink: true },
                            htmlInput: { min: search.from },
                        }}
                    />
                </Stack>

                <CityFilter
                    key={search.city ?? ''}
                    value={search.city}
                    onApply={(city) => update({ city })}
                />

                <FormControl component='fieldset'>
                    <FormLabel component='legend'>How to attend</FormLabel>
                    <FormGroup>
                        {eventModes.map((m) => (
                            <FormControlLabel
                                key={m}
                                label={modeLabels[m]}
                                control={
                                    <Checkbox
                                        size='small'
                                        checked={selected.includes(m)}
                                        disabled={selected.length === 1 && selected.includes(m)}
                                        onChange={(_, on) => toggleMode(m, on)}
                                    />
                                }
                            />
                        ))}
                    </FormGroup>
                </FormControl>

                <FormControl component='fieldset'>
                    <FormLabel component='legend'>Price</FormLabel>
                    <RadioGroup
                        value={search.price ?? 'any'}
                        onChange={(_, v) =>
                            update({ price: v === 'free' || v === 'paid' ? v : undefined })
                        }
                    >
                        <FormControlLabel
                            value='any'
                            control={<Radio size='small' />}
                            label='Any'
                        />
                        <FormControlLabel
                            value='free'
                            control={<Radio size='small' />}
                            label='Free'
                        />
                        <FormControlLabel
                            value='paid'
                            control={<Radio size='small' />}
                            label='Paid'
                        />
                    </RadioGroup>
                </FormControl>

                <FormControlLabel
                    control={
                        <Switch
                            checked={search.available === true}
                            onChange={(_, on) => update({ available: on ? true : undefined })}
                        />
                    }
                    label='Bookable now'
                />
            </Stack>
        </Box>
    );
};

const Results: React.FC<{
    search: DiscoverSearch;
    onPage: (page: number) => void;
    clear: () => void;
}> = ({ search, onPage, clear }) => {
    const query = toSearchQuery(search);
    const { data, error, isPending, isPlaceholderData } = useQuery({
        queryKey: eventsQueryKeys.search(query),
        queryFn: () => eventsApi.search(query),
        placeholderData: keepPreviousData,
    });

    if (error) return <ApiErrorAlert error={error} />;
    return (
        <Stack
            spacing={2}
            sx={{ opacity: isPlaceholderData ? 0.6 : 1, transition: 'opacity 150ms' }}
        >
            <Typography role='status' color='text.secondary'>
                {isPending
                    ? 'Searching…'
                    : data.totalCount === 1
                      ? '1 event'
                      : `${data.totalCount.toLocaleString()} events`}
            </Typography>
            {isPending ? (
                <EventCardGridSkeleton count={6} />
            ) : data.totalCount === 0 ? (
                <EmptyState
                    icon={<SearchOffOutlined />}
                    title='No events match your search.'
                    description='Try other words, fewer filters or different dates.'
                    actions={
                        filterCount(search) > 0 || search.q ? (
                            <Button variant='outlined' onClick={clear}>
                                Clear search and filters
                            </Button>
                        ) : null
                    }
                />
            ) : (
                <>
                    <EventCardGrid events={data.items} label='Search results' />
                    {data.totalPages > 1 ? (
                        <Pagination
                            page={data.page}
                            count={data.totalPages}
                            onChange={(_, page) => onPage(page)}
                            sx={{ alignSelf: 'center' }}
                        />
                    ) : null}
                </>
            )}
        </Stack>
    );
};

/** Removable chips for each filter in force, so people can see and undo them where the results are. */
const ActiveFilters: React.FC<{ search: DiscoverSearch; update: Update }> = ({
    search,
    update,
}) => {
    const categories = useQuery({
        queryKey: catalogQueryKeys.categories,
        queryFn: catalogApi.listCategories,
        staleTime: 30 * 60_000,
    });
    const day = (iso: string) =>
        new Date(`${iso}T00:00:00`).toLocaleDateString(undefined, {
            day: 'numeric',
            month: 'short',
        });
    const chips: { key: string; label: string; clear: Partial<DiscoverSearch> }[] = [];
    if (search.q) chips.push({ key: 'q', label: `“${search.q}”`, clear: { q: undefined } });
    if (search.category) {
        const name = categories.data?.find((c) => c.slug === search.category)?.name;
        chips.push({
            key: 'category',
            label: name ?? search.category,
            clear: { category: undefined },
        });
    }
    if (search.from)
        chips.push({ key: 'from', label: `From ${day(search.from)}`, clear: { from: undefined } });
    if (search.to)
        chips.push({ key: 'to', label: `Until ${day(search.to)}`, clear: { to: undefined } });
    if (search.city) chips.push({ key: 'city', label: search.city, clear: { city: undefined } });
    if (search.mode) {
        chips.push({
            key: 'mode',
            label: modesOf(search.mode)
                .map((m) => modeLabels[m])
                .join(' or '),
            clear: { mode: undefined },
        });
    }
    if (search.price) {
        chips.push({
            key: 'price',
            label: search.price === 'free' ? 'Free only' : 'Paid only',
            clear: { price: undefined },
        });
    }
    if (search.available)
        chips.push({
            key: 'available',
            label: 'Open for booking',
            clear: { available: undefined },
        });
    if (chips.length === 0) return null;
    return (
        <Stack
            direction='row'
            spacing={1}
            useFlexGap
            flexWrap='wrap'
            aria-label='Active filters'
            component='ul'
            sx={{ p: 0, m: 0, listStyle: 'none' }}
        >
            {chips.map((c) => (
                <li key={c.key}>
                    <Chip
                        label={c.label}
                        variant='outlined'
                        // The whole chip removes the filter: Enter or Space as well as Delete.
                        aria-label={`Remove filter: ${c.label}`}
                        onClick={() => update(c.clear)}
                        onDelete={() => update(c.clear)}
                    />
                </li>
            ))}
        </Stack>
    );
};

/** Public event search (FR-DIS-01..04). Everything lives in the URL, so searches can be shared. */
export const SearchPage: React.FC<{ search: DiscoverSearch }> = ({ search }) => {
    const navigate = useNavigate();
    const [sheetOpen, setSheetOpen] = useState(false);
    const go = (next: DiscoverSearch) => void navigate({ to: '/events', search: next });
    // Any new filter starts again from the first page.
    const update: Update = (change) => go({ ...search, ...change, page: undefined });
    const clear = () => go({});
    const clearFilters = () => go({ q: search.q });
    const count = filterCount(search);

    return (
        <Box>
            <PageHeader
                title='Explore events'
                description='Search by name or topic, then narrow down by date, place, price and how you want to attend.'
            />
            <Stack
                direction='row'
                spacing={1}
                alignItems='flex-start'
                sx={{ mb: { xs: 3, md: 4 } }}
            >
                <EventSearchBox
                    key={search.q ?? ''}
                    initial={search.q}
                    size='small'
                    onSearch={(q) => update({ q })}
                />
            </Stack>
            <Box
                sx={{
                    display: 'grid',
                    gap: { xs: 2.5, md: 5 },
                    gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: '248px minmax(0, 1fr)' },
                    alignItems: 'start',
                }}
            >
                {/* Tablet and desktop: filters stay beside the results as you scroll. */}
                <Box
                    sx={{
                        display: { xs: 'none', md: 'block' },
                        position: 'sticky',
                        top: 92,
                        maxHeight: 'calc(100dvh - 108px)',
                        overflowY: 'auto',
                        pr: 1,
                    }}
                >
                    <Filters search={search} update={update} clear={clearFilters} />
                </Box>
                <Stack spacing={2.5} sx={{ minWidth: 0 }}>
                    {/* Phones and small tablets: filters open in a sheet, so results come first. */}
                    <Box sx={{ display: { xs: 'block', md: 'none' } }}>
                        <Button
                            variant='outlined'
                            startIcon={<TuneRounded />}
                            onClick={() => setSheetOpen(true)}
                            aria-haspopup='dialog'
                            endIcon={
                                count > 0 ? (
                                    <Badge badgeContent={count} color='primary' sx={{ mx: 1 }} />
                                ) : undefined
                            }
                        >
                            Filters
                        </Button>
                        <Drawer
                            anchor='bottom'
                            open={sheetOpen}
                            onClose={() => setSheetOpen(false)}
                            slotProps={{
                                paper: {
                                    role: 'dialog',
                                    'aria-label': 'Filters',
                                    sx: {
                                        borderTopLeftRadius: 20,
                                        borderTopRightRadius: 20,
                                        maxHeight: '88dvh',
                                    },
                                },
                            }}
                        >
                            <Box sx={{ p: 2.5, overflowY: 'auto' }}>
                                <Filters search={search} update={update} clear={clearFilters} />
                            </Box>
                            <Box sx={{ p: 2, borderTop: 1, borderColor: 'divider' }}>
                                <Button
                                    variant='contained'
                                    fullWidth
                                    size='large'
                                    onClick={() => setSheetOpen(false)}
                                >
                                    Show results
                                </Button>
                            </Box>
                        </Drawer>
                    </Box>
                    <ActiveFilters search={search} update={update} />
                    <Results
                        search={search}
                        onPage={(page) => go({ ...search, page: page > 1 ? page : undefined })}
                        clear={clear}
                    />
                </Stack>
            </Box>
        </Box>
    );
};

export default SearchPage;
