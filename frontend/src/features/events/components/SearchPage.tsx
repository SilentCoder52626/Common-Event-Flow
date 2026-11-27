import {
    Box,
    Button,
    Checkbox,
    FormControl,
    FormControlLabel,
    FormGroup,
    FormLabel,
    MenuItem,
    Pagination,
    Paper,
    Radio,
    RadioGroup,
    Stack,
    Switch,
    TextField,
    Typography,
} from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useNavigate } from '@tanstack/react-router';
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
        <Paper variant='outlined' component='aside' aria-label='Filters' sx={{ p: 2 }}>
            <Stack spacing={2.5}>
                <Stack direction='row' justifyContent='space-between' alignItems='center'>
                    <Typography variant='h6' component='h2'>
                        Filters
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
        </Paper>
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
                <Stack spacing={1.5} alignItems='flex-start' sx={{ py: 3 }}>
                    <Typography variant='h6' component='p'>
                        No events match your search.
                    </Typography>
                    <Typography color='text.secondary'>
                        Try other words, fewer filters or different dates.
                    </Typography>
                    {filterCount(search) > 0 || search.q ? (
                        <Button variant='outlined' onClick={clear}>
                            Clear search and filters
                        </Button>
                    ) : null}
                </Stack>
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

/** Public event search (FR-DIS-01..04). Everything lives in the URL, so searches can be shared. */
export const SearchPage: React.FC<{ search: DiscoverSearch }> = ({ search }) => {
    const navigate = useNavigate();
    const go = (next: DiscoverSearch) => void navigate({ to: '/events', search: next });
    // Any new filter starts again from the first page.
    const update: Update = (change) => go({ ...search, ...change, page: undefined });
    const clear = () => go({});

    return (
        <Stack spacing={3}>
            <Stack spacing={2}>
                <Typography variant='h1'>Explore events</Typography>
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
                    gap: 3,
                    gridTemplateColumns: { xs: '1fr', md: '260px 1fr' },
                    alignItems: 'start',
                }}
            >
                <Filters search={search} update={update} clear={() => go({ q: search.q })} />
                <Results
                    search={search}
                    onPage={(page) => go({ ...search, page: page > 1 ? page : undefined })}
                    clear={clear}
                />
            </Box>
        </Stack>
    );
};

export default SearchPage;
