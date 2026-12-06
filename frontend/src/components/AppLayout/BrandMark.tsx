import { Box, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import { Link } from '@tanstack/react-router';
import React, { useId } from 'react';

/** The mark: an admission ticket, notched at both sides, with a perforation line. Decorative. */
export const TicketGlyph: React.FC<{ size?: number }> = ({ size = 28 }) => {
    // One per instance: the glyph appears in the bar, the menu and the footer at once.
    const maskId = `ef-ticket-${useId().replace(/[^a-zA-Z0-9_-]/g, '')}`;
    return (
        <Box
            component='svg'
            viewBox='0 0 32 32'
            width={size}
            height={size}
            aria-hidden
            focusable='false'
            sx={{ display: 'block', flexShrink: 0, color: 'text.primary' }}
        >
            <defs>
                <mask id={maskId}>
                    <rect width='32' height='32' fill='#fff' />
                    <circle cx='0' cy='16' r='4.5' fill='#000' />
                    <circle cx='32' cy='16' r='4.5' fill='#000' />
                    <path
                        d='M21.5 6v20'
                        stroke='#000'
                        strokeWidth='1.6'
                        strokeDasharray='2.2 2.2'
                    />
                </mask>
            </defs>
            <rect
                x='1'
                y='4'
                width='30'
                height='24'
                rx='5'
                fill='currentColor'
                mask={`url(#${maskId})`}
            />
        </Box>
    );
};

const styles: Record<string, SxProps<Theme>> = {
    link: {
        display: 'inline-flex',
        alignItems: 'center',
        gap: 1.25,
        color: 'text.primary',
        textDecoration: 'none',
        borderRadius: 1,
        flexShrink: 0,
        '&:focus-visible': (theme) => ({
            outline: `2px solid ${theme.vars?.palette.primary.main}`,
            outlineOffset: 4,
        }),
    },
    word: {
        fontWeight: 650,
        fontSize: '1.0625rem',
        letterSpacing: '-0.02em',
        whiteSpace: 'nowrap',
        // The narrowest phones keep just the mark, so the whole bar fits 320px (WCAG 1.4.10).
        '@media (max-width: 359.95px)': { display: 'none' },
    },
};

/** The wordmark, linking home. Its accessible name stays the product name at every width. */
export const BrandMark: React.FC = () => (
    <Box component={Link} to='/' aria-label='CommonEventFlow home' sx={styles.link}>
        <TicketGlyph />
        <Typography component='span' sx={styles.word}>
            CommonEventFlow
        </Typography>
    </Box>
);

export default BrandMark;
