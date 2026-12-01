import { Box, ListItemButton, Typography } from '@mui/material';
import React from 'react';
import { relativeTime } from '../helpers/relativeTime';
import type { InboxItem } from '../types';

interface InboxListProps {
    items: InboxItem[];
    onOpen: (item: InboxItem) => void;
    /** "now" for relative times; passed in so a list does not re-render on its own. */
    nowMs: number;
    compact?: boolean;
}

/**
 * Notifications, newest first. Unread ones carry a dot and a bolder title, and say "Unread" to screen
 * readers (never the dot alone).
 */
export const InboxList: React.FC<InboxListProps> = ({ items, onOpen, nowMs, compact = false }) => (
    <Box component='ul' sx={{ m: 0, p: 0, listStyle: 'none' }} aria-label='Notifications'>
        {items.map((item) => {
            const unread = item.readAtUtc === null;
            return (
                <Box component='li' key={item.id} sx={{ borderBottom: 1, borderColor: 'divider' }}>
                    <ListItemButton
                        onClick={() => onOpen(item)}
                        sx={{
                            alignItems: 'flex-start',
                            gap: 1.5,
                            py: compact ? 1.25 : 1.75,
                            px: compact ? 2 : { xs: 1, sm: 2 },
                        }}
                    >
                        <Box
                            aria-hidden
                            sx={{
                                width: 8,
                                height: 8,
                                mt: 0.9,
                                flexShrink: 0,
                                borderRadius: '50%',
                                bgcolor: unread ? 'primary.main' : 'transparent',
                            }}
                        />
                        <Box sx={{ minWidth: 0, flex: 1 }}>
                            <Typography sx={{ fontWeight: unread ? 700 : 400, lineHeight: 1.35 }}>
                                {unread ? (
                                    <Box component='span' sx={visuallyHidden}>
                                        Unread:{' '}
                                    </Box>
                                ) : null}
                                {item.title}
                            </Typography>
                            <Typography
                                variant='body2'
                                color='text.secondary'
                                sx={{
                                    display: '-webkit-box',
                                    WebkitLineClamp: compact ? 2 : 3,
                                    WebkitBoxOrient: 'vertical',
                                    overflow: 'hidden',
                                }}
                            >
                                {item.body}
                            </Typography>
                            <Typography variant='caption' color='text.secondary'>
                                <time dateTime={item.createdAtUtc}>
                                    {relativeTime(item.createdAtUtc, nowMs)}
                                </time>
                            </Typography>
                        </Box>
                    </ListItemButton>
                </Box>
            );
        })}
    </Box>
);

const visuallyHidden = {
    position: 'absolute',
    width: 1,
    height: 1,
    overflow: 'hidden',
    clip: 'rect(0 0 0 0)',
    whiteSpace: 'nowrap',
} as const;

export default InboxList;
