import ArrowBackRounded from '@mui/icons-material/ArrowBackRounded';
import { Box } from '@mui/material';
import { createLink } from '@tanstack/react-router';
import React from 'react';

/**
 * "Back to …" above a page title: quiet, with an arrow, and named by its text alone (the arrow is
 * decorative). Hidden when printing.
 */
const BackAnchor = React.forwardRef<
    HTMLAnchorElement,
    React.AnchorHTMLAttributes<HTMLAnchorElement>
>(({ children, ...anchor }, ref) => (
    <Box
        component='a'
        ref={ref}
        {...anchor}
        sx={{
            display: 'inline-flex',
            alignItems: 'center',
            alignSelf: 'flex-start',
            gap: 0.75,
            minHeight: 32,
            color: 'text.secondary',
            fontSize: '0.875rem',
            fontWeight: 500,
            textDecoration: 'none',
            borderRadius: 1,
            transition: 'color 150ms',
            displayPrint: 'none',
            '&:hover': { color: 'text.primary' },
            '&:hover svg': { transform: 'translateX(-2px)' },
            '& svg': { transition: 'transform 150ms' },
            '&:focus-visible': {
                outline: '2px solid',
                outlineColor: 'primary.main',
                outlineOffset: 2,
            },
        }}
    >
        <ArrowBackRounded sx={{ fontSize: 18 }} aria-hidden />
        {children}
    </Box>
));
BackAnchor.displayName = 'BackAnchor';

// eslint-disable-next-line react-refresh/only-export-components -- createLink returns a component; the rule cannot tell
export const BackLink = createLink(BackAnchor);

export default BackLink;
