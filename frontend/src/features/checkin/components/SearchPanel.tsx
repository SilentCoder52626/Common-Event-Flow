import { Alert, Box, Button, Chip, Stack, TextField, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import React, { useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { checkInApi, checkInKeys } from '../api/checkInApi';
import { timeAt } from '../helpers/checkInText';

interface SearchPanelProps {
    eventId: string;
    timeZoneId: string;
    busy: boolean;
    onCheckIn: (code: string) => void;
}

/** Finding someone without a scannable code: by name, email, ticket code or booking number (FR-CHK-10). */
export const SearchPanel: React.FC<SearchPanelProps> = ({
    eventId,
    timeZoneId,
    busy,
    onCheckIn,
}) => {
    const [text, setText] = useState('');
    const [query, setQuery] = useState('');
    const results = useQuery({
        queryKey: checkInKeys.search(eventId, query),
        queryFn: () => checkInApi.search(eventId, query),
        enabled: query.length >= 2,
    });

    return (
        <Stack component='section' spacing={1.5} aria-labelledby='find-heading'>
            <Typography id='find-heading' variant='h5' component='h2'>
                Find a ticket
            </Typography>
            <Stack
                component='form'
                role='search'
                direction='row'
                spacing={1}
                onSubmit={(e: React.FormEvent) => {
                    e.preventDefault();
                    setQuery(text.trim());
                }}
            >
                <TextField
                    label='Name, email, ticket code or booking number'
                    value={text}
                    onChange={(e) => setText(e.target.value)}
                    size='small'
                    fullWidth
                    slotProps={{
                        htmlInput: { maxLength: 100, autoComplete: 'off', enterKeyHint: 'search' },
                    }}
                />
                <Button type='submit' variant='outlined' disabled={text.trim().length < 2}>
                    Find
                </Button>
            </Stack>
            <ApiErrorAlert error={results.error} />
            {results.data && results.data.length === 0 ? (
                <Alert severity='info' role='status'>
                    No ticket for this event matches “{query}”.
                </Alert>
            ) : null}
            {results.data && results.data.length > 0 ? (
                <Box
                    component='ul'
                    aria-label='Matching tickets'
                    sx={{ m: 0, p: 0, listStyle: 'none' }}
                >
                    {results.data.map((c) => {
                        const inside = c.checkedInAtUtc !== null;
                        return (
                            <Box
                                component='li'
                                key={c.ticketId}
                                sx={{
                                    display: 'flex',
                                    flexWrap: 'wrap',
                                    gap: 1.5,
                                    alignItems: 'center',
                                    justifyContent: 'space-between',
                                    py: 1.25,
                                    borderBottom: 1,
                                    borderColor: 'divider',
                                }}
                            >
                                <Stack spacing={0.25} sx={{ minWidth: 0 }}>
                                    <Typography sx={{ fontWeight: 600 }}>
                                        {c.attendeeName}
                                    </Typography>
                                    <Typography variant='body2' color='text.secondary'>
                                        {c.admission}, {c.attendeeEmail}
                                    </Typography>
                                    <Typography variant='body2' color='text.secondary'>
                                        Ticket {c.code}, booking {c.bookingNumber}
                                    </Typography>
                                </Stack>
                                {c.status === 'Void' ? (
                                    <Chip label='Cancelled' size='small' />
                                ) : inside ? (
                                    <Chip
                                        label={`In at ${timeAt(c.checkedInAtUtc ?? '', timeZoneId)}`}
                                        size='small'
                                        color='success'
                                    />
                                ) : (
                                    <Button
                                        variant='contained'
                                        size='small'
                                        disabled={busy}
                                        onClick={() => onCheckIn(c.code)}
                                        aria-label={`Check in ${c.attendeeName}, ticket ${c.code}`}
                                    >
                                        Check in
                                    </Button>
                                )}
                            </Box>
                        );
                    })}
                </Box>
            ) : null}
        </Stack>
    );
};

export default SearchPanel;
