import { Box, Stack, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import React from 'react';

interface EmptyStateProps {
    /** What is missing, said plainly. */
    title: string;
    /** What to do about it. */
    description?: React.ReactNode;
    /** A decorative icon; hidden from assistive tech. */
    icon?: React.ReactNode;
    /** The next step: usually one button, at most two. */
    actions?: React.ReactNode;
    /** Heading level of the title. Use 1 when the empty state is the whole page. */
    level?: 1 | 2 | 3;
    /** Live status for results that change in place (search, filters). */
    live?: boolean;
    sx?: SxProps<Theme>;
}

const variants = { 1: 'h2', 2: 'h5', 3: 'h6' } as const;

/** Nothing to show yet: says why, and offers the way forward. */
export const EmptyState: React.FC<EmptyStateProps> = ({
    title,
    description,
    icon,
    actions,
    level = 2,
    live = false,
    sx,
}) => (
    <Stack
        role={live ? 'status' : undefined}
        spacing={1.5}
        alignItems='flex-start'
        sx={[
            {
                py: { xs: 4, md: 6 },
                px: { xs: 2.5, md: 4 },
                border: 1,
                borderStyle: 'dashed',
                borderColor: 'divider',
                borderRadius: 3.5,
            },
            ...(Array.isArray(sx) ? sx : [sx]),
        ]}
    >
        {icon ? (
            <Box
                aria-hidden
                sx={{
                    display: 'grid',
                    placeItems: 'center',
                    width: 44,
                    height: 44,
                    borderRadius: '50%',
                    bgcolor: 'action.hover',
                    color: 'text.secondary',
                    mb: 0.5,
                }}
            >
                {icon}
            </Box>
        ) : null}
        <Typography variant={variants[level]} component={`h${level}`}>
            {title}
        </Typography>
        {description ? (
            <Typography color='text.secondary' sx={{ maxWidth: '56ch' }}>
                {description}
            </Typography>
        ) : null}
        {actions ? (
            <Stack direction='row' spacing={1} useFlexGap flexWrap='wrap' sx={{ pt: 1 }}>
                {actions}
            </Stack>
        ) : null}
    </Stack>
);

export default EmptyState;
