import { Box, Stack, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import { createLink } from '@tanstack/react-router';
import React from 'react';
import { visuallyHidden } from '@/lib/a11y';
import { champagne, fonts, ivory, radius, stub } from '@/theme/tokens';

interface DateStubAnchorProps extends React.AnchorHTMLAttributes<HTMLAnchorElement> {
    /** Day of the month, set large on the stub. */
    day: string;
    /** The rest of the date under it, e.g. "Mar 2027". */
    rest: string;
    /**
     * The full date for screen readers, when the row's own text does not say it (the stub is
     * decorative). Leave it out when the date is already in the content.
     */
    dateLabel?: string;
    /** Right-hand detail from tablet width up (below the content on phones): usually a status chip. */
    trailing?: React.ReactNode;
}

const styles: Record<string, SxProps<Theme>> = {
    root: {
        display: 'flex',
        alignItems: 'stretch',
        color: 'inherit',
        textDecoration: 'none',
        border: 1,
        borderColor: 'divider',
        borderRadius: `${radius.lg}px`,
        bgcolor: 'background.paper',
        overflow: 'hidden',
        transition: 'border-color 150ms, box-shadow 150ms',
        '&:hover': { borderColor: 'text.secondary', boxShadow: 3 },
        '&:focus-visible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 2 },
    },
    stub: (theme) => ({
        width: { xs: 72, sm: 88 },
        flexShrink: 0,
        display: 'flex',
        flexDirection: 'column',
        alignItems: 'center',
        justifyContent: 'center',
        backgroundColor: stub.light,
        color: ivory[100],
        borderRight: '1px dashed',
        borderColor: champagne[500],
        py: 2,
        ...theme.applyStyles('dark', { backgroundColor: stub.dark }),
    }),
};

const DateStubAnchor = React.forwardRef<HTMLAnchorElement, DateStubAnchorProps>(
    ({ day, rest, dateLabel, trailing, children, ...anchor }, ref) => (
        <Box component='a' ref={ref} {...anchor} sx={styles.root}>
            {/* Decorative: the date is in the row's text, or in dateLabel for screen readers. */}
            <Box aria-hidden sx={styles.stub}>
                <Typography sx={{ fontFamily: fonts.serif, fontSize: '2.25rem', lineHeight: 1 }}>
                    {day}
                </Typography>
                <Typography variant='caption' sx={{ color: champagne[300], mt: 0.5 }}>
                    {rest}
                </Typography>
            </Box>
            <Stack
                direction={{ xs: 'column', sm: 'row' }}
                spacing={{ xs: 1, sm: 2 }}
                alignItems={{ xs: 'flex-start', sm: 'center' }}
                sx={{ flex: 1, minWidth: 0, p: { xs: 2, sm: 2.5 } }}
            >
                <Stack spacing={0.5} sx={{ minWidth: 0, flex: 1 }}>
                    {children}
                    {/* After the content, so the title is heard first. */}
                    {dateLabel ? (
                        <Box component='span' sx={visuallyHidden}>
                            {dateLabel}
                        </Box>
                    ) : null}
                </Stack>
                {trailing ? <Box sx={{ flexShrink: 0 }}>{trailing}</Box> : null}
            </Stack>
        </Box>
    ),
);
DateStubAnchor.displayName = 'DateStubAnchor';

/**
 * A list row printed like a ticket: a dark stub with the date, then the row's content. The whole
 * row is one router link (typed `to` and `params`; middle-click opens a new tab).
 */
// eslint-disable-next-line react-refresh/only-export-components -- createLink returns a component; the rule cannot tell
export const DateStubRow = createLink(DateStubAnchor);

export default DateStubRow;
