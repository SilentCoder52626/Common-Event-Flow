import { Box, ListItemButton, Typography } from '@mui/material';
import React from 'react';
import { relativeTime } from '../helpers/relativeTime';
import type { InboxItem } from '../types';
import { visuallyHidden } from '@/lib/a11y';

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
                <Box
                    component='li'
                    key={item.id}
                    sx={{
                        borderBottom: 1,
                        borderColor: 'divider',
                        '&:last-of-type': { borderBottom: 0 },
                    }}
                >
                    <ListItemButton
                        onClick={() => onOpen(item)}
                        sx={{
                            alignItems: 'flex-start',
                            gap: 1.5,
                            py: compact ? 1.25 : 2,
                            px: compact ? 2 : { xs: 2, sm: 2.5 },
                            borderRadius: 0,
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
                                bgcolor: unread ? 'secondary.main' : 'transparent',
                            }}
                        />
                        <Box sx={{ minWidth: 0, flex: 1 }}>
                            <Typography sx={{ fontWeight: unread ? 600 : 400, lineHeight: 1.35 }}>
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

export default InboxList;
