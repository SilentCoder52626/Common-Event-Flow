import { TableContainer } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import React from 'react';

interface ScrollTableProps {
    /** Names the region for screen readers, usually the table's own label. */
    label: string;
    children: React.ReactNode;
    sx?: SxProps<Theme>;
}

/**
 * A table container that scrolls sideways on narrow screens and can be reached by keyboard
 * (WCAG 2.1.1): it takes focus, so arrow keys scroll it, and shows where focus is. Use it for
 * tables with nothing focusable inside; tables with links or buttons are reachable anyway.
 */
export const ScrollTable: React.FC<ScrollTableProps> = ({ label, children, sx }) => (
    <TableContainer
        role='region'
        aria-label={label}
        tabIndex={0}
        sx={[
            {
                overflowX: 'auto',
                '&:focus-visible': {
                    outline: 2,
                    outlineStyle: 'solid',
                    outlineColor: 'primary.main',
                    outlineOffset: 2,
                },
            },
            ...(Array.isArray(sx) ? sx : [sx]),
        ]}
    >
        {children}
    </TableContainer>
);

export default ScrollTable;
