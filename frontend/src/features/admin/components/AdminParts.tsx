import InboxOutlined from '@mui/icons-material/InboxOutlined';
import SearchOffOutlined from '@mui/icons-material/SearchOffOutlined';
import {
    Box,
    Button,
    Chip,
    Pagination,
    Stack,
    TableContainer,
    TextField,
    Typography,
} from '@mui/material';
import type { UseQueryResult } from '@tanstack/react-query';
import React from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { BackLink as SharedBackLink } from '~components/BackLink/BackLink';
import { EmptyState } from '~components/EmptyState/EmptyState';
import { PageHeader } from '~components/PageHeader/PageHeader';
import type { StatusLook } from '../helpers/labels';
import type { Page } from '../types';

export const StatusChip: React.FC<{ look: StatusLook; variant?: 'filled' | 'outlined' }> = ({
    look,
    variant,
}) => (
    <Chip
        size='small'
        label={look.label}
        color={look.color}
        variant={variant ?? (look.color === 'default' ? 'outlined' : 'filled')}
    />
);

/** Back to the list a detail page came from: the app-wide back link. */
export const BackLink: React.FC<{ to: string; children: React.ReactNode }> = ({ to, children }) => (
    <SharedBackLink to={to}>{children}</SharedBackLink>
);

/** A page's title and what it is for: the app-wide page header, so admin pages match the rest. */
export const AdminPageHeader: React.FC<{
    title: string;
    description?: React.ReactNode;
    actions?: React.ReactNode;
    /** A line above the title, e.g. a link back to the list. */
    back?: React.ReactNode;
}> = ({ title, description, actions, back }) => (
    <PageHeader
        title={title}
        description={description}
        actions={actions}
        context={back}
        sx={{ mb: 0 }}
    />
);

/** A titled part of a detail page. */
export const Section: React.FC<{
    title: string;
    children: React.ReactNode;
    actions?: React.ReactNode;
}> = ({ title, children, actions }) => {
    const id = `section-${title.toLowerCase().replace(/[^a-z0-9]+/g, '-')}`;
    return (
        <Box component='section' aria-labelledby={id}>
            <Stack
                direction='row'
                justifyContent='space-between'
                alignItems='center'
                spacing={2}
                sx={{ mb: 1.5 }}
            >
                <Typography id={id} variant='h4' component='h2'>
                    {title}
                </Typography>
                {actions}
            </Stack>
            {children}
        </Box>
    );
};

/** Label and value pairs, two columns on wide screens. */
export const FactList: React.FC<{ facts: [string, React.ReactNode][] }> = ({ facts }) => (
    <Box
        component='dl'
        sx={{
            m: 0,
            display: 'grid',
            gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, minmax(0, 1fr))' },
            columnGap: 4,
            rowGap: 2,
        }}
    >
        {facts.map(([label, value]) => (
            <Box key={label}>
                <Typography component='dt' variant='body2' color='text.secondary'>
                    {label}
                </Typography>
                <Typography
                    component='dd'
                    sx={{ m: 0, mt: 0.25, fontWeight: 500, overflowWrap: 'anywhere' }}
                >
                    {value}
                </Typography>
            </Box>
        ))}
    </Box>
);

/** One row of filters above the list they scope; submitting applies the text search. */
export const FilterBar: React.FC<{
    label: string;
    text: string;
    onText: (text: string) => void;
    onSubmit: () => void;
    children?: React.ReactNode;
    onClear?: (() => void) | undefined;
}> = ({ label, text, onText, onSubmit, children, onClear }) => (
    <Stack
        component='form'
        role='search'
        aria-label={label}
        direction={{ xs: 'column', md: 'row' }}
        spacing={1.5}
        alignItems={{ md: 'center' }}
        flexWrap='wrap'
        useFlexGap
        onSubmit={(e: React.FormEvent) => {
            e.preventDefault();
            onSubmit();
        }}
    >
        {/* The text field comes first: it is what people reach for. */}
        <TextSearch label={label} value={text} onChange={onText} />
        {children}
        <Button type='submit' variant='outlined'>
            Search
        </Button>
        {onClear ? (
            <Button type='button' onClick={onClear}>
                Clear filters
            </Button>
        ) : null}
    </Stack>
);

const TextSearch: React.FC<{ label: string; value: string; onChange: (v: string) => void }> = ({
    label,
    value,
    onChange,
}) => (
    <TextField
        label={label}
        size='small'
        value={value}
        onChange={(e) => onChange(e.target.value)}
        sx={{ minWidth: { md: 300 }, flex: { md: '1 1 300px' } }}
        slotProps={{ htmlInput: { maxLength: 100, enterKeyHint: 'search' } }}
    />
);

interface ListFrameProps<T> {
    query: UseQueryResult<Page<T>>;
    /** "3 accounts" */
    count: (n: number) => string;
    /** Shown when nothing matches the filters. */
    noMatch: string;
    /** Shown when there is nothing at all yet. */
    empty: string;
    filtered: boolean;
    onPage: (page: number) => void;
    children: (items: T[]) => React.ReactNode;
}

/**
 * A paged list: the count, the table (dimmed while the next page loads, so the frame never jumps),
 * an empty state that says why, and the pager.
 */
export function ListFrame<T>({
    query,
    count,
    noMatch,
    empty,
    filtered,
    onPage,
    children,
}: ListFrameProps<T>): React.ReactElement {
    const data = query.data;
    return (
        <Stack spacing={2}>
            <ApiErrorAlert error={query.error} />
            <Typography role='status' color='text.secondary' sx={{ minHeight: 24 }}>
                {data ? count(data.totalCount) : query.isPending ? 'Loading…' : ''}
            </Typography>
            {data && data.totalCount === 0 ? (
                <EmptyState
                    icon={filtered ? <SearchOffOutlined /> : <InboxOutlined />}
                    title={filtered ? noMatch : empty}
                />
            ) : null}
            {data && data.totalCount > 0 ? (
                <TableContainer
                    sx={{
                        border: 1,
                        borderColor: 'divider',
                        borderRadius: 3.5,
                        bgcolor: 'background.paper',
                        overflowX: 'auto',
                        '& thead th': { whiteSpace: 'nowrap' },
                        '& tbody tr:last-of-type td': { borderBottom: 0 },
                        opacity: query.isPlaceholderData ? 0.6 : 1,
                        transition: 'opacity 120ms',
                    }}
                >
                    {children(data.items)}
                </TableContainer>
            ) : null}
            {data && data.totalPages > 1 ? (
                <Pagination
                    page={data.page}
                    count={data.totalPages}
                    onChange={(_, next) => onPage(next)}
                    sx={{ alignSelf: 'center' }}
                />
            ) : null}
        </Stack>
    );
}
