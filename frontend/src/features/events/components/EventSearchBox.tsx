import SearchOutlined from '@mui/icons-material/SearchOutlined';
import { Button, InputAdornment, Stack, TextField } from '@mui/material';
import React, { useState } from 'react';

/** Free-text search: submits the trimmed text (empty clears it). */
export const EventSearchBox: React.FC<{
    initial?: string;
    onSearch: (text: string | undefined) => void;
    size?: 'medium' | 'small';
}> = ({ initial = '', onSearch, size = 'medium' }) => {
    const [text, setText] = useState(initial);
    return (
        <Stack
            component='form'
            role='search'
            direction='row'
            spacing={1}
            onSubmit={(e: React.FormEvent) => {
                e.preventDefault();
                onSearch(text.trim() === '' ? undefined : text.trim());
            }}
            sx={{ width: '100%', maxWidth: 640 }}
        >
            <TextField
                label='Search events'
                placeholder='Title or topic, e.g. design'
                value={text}
                onChange={(e) => setText(e.target.value)}
                size={size}
                fullWidth
                slotProps={{
                    htmlInput: { maxLength: 100, enterKeyHint: 'search' },
                    input: {
                        startAdornment: (
                            <InputAdornment position='start'>
                                <SearchOutlined fontSize='small' />
                            </InputAdornment>
                        ),
                    },
                }}
            />
            <Button type='submit' variant='contained' size={size === 'small' ? 'medium' : 'large'}>
                Search
            </Button>
        </Stack>
    );
};

export default EventSearchBox;
