import { Box, Stack, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import React from 'react';

interface PageHeaderProps {
    /** The page's one h1. The document title is taken from it. */
    title: React.ReactNode;
    /** One or two sentences on what the page is for. */
    description?: React.ReactNode;
    /** Primary page actions, right-aligned from tablet width up and below the title on phones. */
    actions?: React.ReactNode;
    /** Small context above the title, such as a back link. Not a decorative label. */
    context?: React.ReactNode;
    sx?: SxProps<Theme>;
}

/** The top of a working page: title, purpose and primary actions, aligned the same everywhere. */
export const PageHeader: React.FC<PageHeaderProps> = ({
    title,
    description,
    actions,
    context,
    sx,
}) => (
    <Stack
        component='header'
        direction={{ xs: 'column', sm: 'row' }}
        spacing={{ xs: 2, sm: 3 }}
        alignItems={{ xs: 'stretch', sm: 'flex-end' }}
        justifyContent='space-between'
        sx={[{ mb: { xs: 3, md: 4 } }, ...(Array.isArray(sx) ? sx : [sx])]}
    >
        <Stack spacing={1} sx={{ minWidth: 0, maxWidth: 720 }}>
            {context ? <Box>{context}</Box> : null}
            <Typography variant='h1' sx={{ overflowWrap: 'anywhere' }}>
                {title}
            </Typography>
            {description ? (
                <Typography color='text.secondary' sx={{ maxWidth: '62ch' }}>
                    {description}
                </Typography>
            ) : null}
        </Stack>
        {actions ? (
            <Stack direction='row' spacing={1} useFlexGap flexWrap='wrap' sx={{ flexShrink: 0 }}>
                {actions}
            </Stack>
        ) : null}
    </Stack>
);

export default PageHeader;
