import {
    Box,
    Button,
    Chip,
    Link as MuiLink,
    MenuItem,
    Stack,
    Table,
    TableBody,
    TableCell,
    TableHead,
    TableRow,
    TextField,
    Typography,
} from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { TextLink } from '~components/TextLink/TextLink';
import React, { useState } from 'react';
import { adminApi, adminKeys } from '../api/adminApi';
import { entityLabel, entityTypes, toAuditQuery, type AuditFilters } from '../helpers/audit';
import { changedFields, counted, formatInstant, formatValue } from '../helpers/format';
import { actionLabel } from '../helpers/labels';
import type { AuditEntry } from '../types';
import { AdminPageHeader, ListFrame } from './AdminParts';

/** Where an entry's record can be opened in the admin area, if anywhere. */
const EntityLink: React.FC<{ entry: AuditEntry }> = ({ entry }) => {
    const label = entityLabel(entry.entityType);
    switch (entry.entityType) {
        case 'User':
            return (
                <TextLink to='/admin/users/$userId' params={{ userId: entry.entityId }}>
                    Open account
                </TextLink>
            );
        case 'Payment':
            return (
                <TextLink to='/admin/payments/$paymentId' params={{ paymentId: entry.entityId }}>
                    Open payment
                </TextLink>
            );
        case 'Booking':
            return (
                <TextLink to='/admin/bookings/$bookingId' params={{ bookingId: entry.entityId }}>
                    Open booking
                </TextLink>
            );
        default:
            return (
                <Typography variant='body2' component='span'>
                    {label}
                </Typography>
            );
    }
};

const Changes: React.FC<{ entry: AuditEntry }> = ({ entry }) => {
    const fields = changedFields(entry.before, entry.after);
    if (fields.length === 0)
        return <Typography color='text.secondary'>No details recorded.</Typography>;
    return (
        <Box
            component='dl'
            sx={{
                m: 0,
                display: 'grid',
                gridTemplateColumns: 'auto minmax(0, 1fr)',
                columnGap: 1.5,
                rowGap: 0.5,
            }}
        >
            {fields.map((f) => (
                <React.Fragment key={f.field}>
                    <Typography component='dt' variant='body2' color='text.secondary'>
                        {f.field}
                    </Typography>
                    <Typography
                        component='dd'
                        variant='body2'
                        sx={{ m: 0, overflowWrap: 'anywhere' }}
                    >
                        {entry.before === null
                            ? formatValue(f.after)
                            : entry.after === null
                              ? `${formatValue(f.before)} (removed)`
                              : `${formatValue(f.before)} → ${formatValue(f.after)}`}
                    </Typography>
                </React.Fragment>
            ))}
        </Box>
    );
};

interface AuditLogPageProps {
    filters: AuditFilters;
    page: number;
    onNavigate: (filters: AuditFilters, page: number) => void;
}

/** Who changed what, when, and why (FR-ADM-06). */
export const AuditLogPage: React.FC<AuditLogPageProps> = ({ filters, page, onNavigate }) => {
    const query = toAuditQuery(filters);
    const [from, setFrom] = useState(filters.from ?? '');
    const [to, setTo] = useState(filters.to ?? '');
    const list = useQuery({
        queryKey: adminKeys.audit(query, page),
        queryFn: () => adminApi.listAudit(query, page),
        placeholderData: keepPreviousData,
    });
    const actions = useQuery({ queryKey: adminKeys.auditActions, queryFn: adminApi.auditActions });
    const filtered = Object.values(filters).some((v) => v !== undefined);
    const rangeError = from && to && to < from ? 'The end is before the start' : undefined;

    return (
        <Stack spacing={3}>
            <AdminPageHeader
                title='Audit log'
                description='Every change to events, accounts, payments and settings that someone made on purpose, newest first, with their reason where one was asked for.'
            />
            <Stack
                component='form'
                role='search'
                aria-label='Filter the audit log'
                direction={{ xs: 'column', md: 'row' }}
                spacing={1.5}
                alignItems={{ md: 'flex-start' }}
                flexWrap='wrap'
                useFlexGap
                onSubmit={(e: React.FormEvent) => {
                    e.preventDefault();
                    if (rangeError) return;
                    onNavigate({ ...filters, from: from || undefined, to: to || undefined }, 1);
                }}
            >
                <TextField
                    select
                    size='small'
                    label='What happened'
                    value={filters.action ?? ''}
                    onChange={(e) =>
                        onNavigate({ ...filters, action: e.target.value || undefined }, 1)
                    }
                    sx={{ minWidth: 230 }}
                >
                    <MenuItem value=''>Anything</MenuItem>
                    {(actions.data ?? (filters.action ? [filters.action] : [])).map((a) => (
                        <MenuItem key={a} value={a}>
                            {actionLabel(a)}
                        </MenuItem>
                    ))}
                </TextField>
                <TextField
                    select
                    size='small'
                    label='To what'
                    value={filters.entityType ?? ''}
                    onChange={(e) =>
                        onNavigate({ ...filters, entityType: e.target.value || undefined }, 1)
                    }
                    sx={{ minWidth: 190 }}
                >
                    <MenuItem value=''>Anything</MenuItem>
                    {entityTypes.map((t) => (
                        <MenuItem key={t.value} value={t.value}>
                            {t.label}
                        </MenuItem>
                    ))}
                </TextField>
                <TextField
                    size='small'
                    type='date'
                    label='From'
                    value={from}
                    onChange={(e) => setFrom(e.target.value)}
                    slotProps={{ inputLabel: { shrink: true } }}
                />
                <TextField
                    size='small'
                    type='date'
                    label='To'
                    value={to}
                    onChange={(e) => setTo(e.target.value)}
                    error={!!rangeError}
                    helperText={rangeError}
                    slotProps={{ inputLabel: { shrink: true } }}
                />
                <Button type='submit' variant='outlined'>
                    Apply dates
                </Button>
                {filtered ? (
                    <Button
                        type='button'
                        onClick={() => {
                            setFrom('');
                            setTo('');
                            onNavigate({}, 1);
                        }}
                    >
                        Clear filters
                    </Button>
                ) : null}
            </Stack>
            {filters.entityId || filters.actorUserId ? (
                <Stack direction='row' spacing={1}>
                    {filters.entityId ? (
                        <Chip
                            label='Changes to one record'
                            onDelete={() => onNavigate({ ...filters, entityId: undefined }, 1)}
                        />
                    ) : null}
                    {filters.actorUserId ? (
                        <Chip
                            label="One person's actions"
                            onDelete={() => onNavigate({ ...filters, actorUserId: undefined }, 1)}
                        />
                    ) : null}
                </Stack>
            ) : null}
            <ListFrame
                query={list}
                count={counted('entry', 'entries')}
                noMatch='Nothing recorded matches these filters.'
                empty='Nothing recorded yet.'
                filtered={filtered}
                onPage={(next) => onNavigate(filters, next)}
            >
                {(entries) => (
                    <Table aria-label='Audit log' sx={{ minWidth: 760 }}>
                        <TableHead>
                            <TableRow>
                                <TableCell>When</TableCell>
                                <TableCell>What</TableCell>
                                <TableCell>Who</TableCell>
                                <TableCell>Changes</TableCell>
                            </TableRow>
                        </TableHead>
                        <TableBody>
                            {entries.map((e) => (
                                <TableRow key={e.id} sx={{ verticalAlign: 'top' }}>
                                    <TableCell sx={{ whiteSpace: 'nowrap' }}>
                                        {formatInstant(e.atUtc)}
                                    </TableCell>
                                    <TableCell sx={{ minWidth: 180 }}>
                                        <Typography sx={{ fontWeight: 600 }}>
                                            {actionLabel(e.action)}
                                        </Typography>
                                        <Stack
                                            direction='row'
                                            spacing={1.5}
                                            sx={{ typography: 'body2' }}
                                        >
                                            <EntityLink entry={e} />
                                            {filters.entityId === e.entityId ? null : (
                                                <MuiLink
                                                    component='button'
                                                    type='button'
                                                    variant='body2'
                                                    onClick={() =>
                                                        onNavigate({ entityId: e.entityId }, 1)
                                                    }
                                                >
                                                    Its history
                                                </MuiLink>
                                            )}
                                        </Stack>
                                    </TableCell>
                                    <TableCell sx={{ maxWidth: 220 }}>
                                        {e.actorUserId ? (
                                            <>
                                                <TextLink
                                                    to='/admin/users/$userId'
                                                    params={{ userId: e.actorUserId }}
                                                >
                                                    {e.actorName ?? 'Unknown account'}
                                                </TextLink>
                                                <Typography
                                                    variant='body2'
                                                    color='text.secondary'
                                                    sx={{ overflowWrap: 'anywhere' }}
                                                >
                                                    {e.actorEmail}
                                                </Typography>
                                            </>
                                        ) : (
                                            'The system'
                                        )}
                                    </TableCell>
                                    <TableCell sx={{ maxWidth: 380 }}>
                                        <Changes entry={e} />
                                    </TableCell>
                                </TableRow>
                            ))}
                        </TableBody>
                    </Table>
                )}
            </ListFrame>
        </Stack>
    );
};

export default AuditLogPage;
