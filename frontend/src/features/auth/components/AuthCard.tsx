import { Box, Paper, Stack, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import React from 'react';
import { TicketGlyph } from '~components/AppLayout/BrandMark';
import { fonts, radius } from '@/theme/tokens';

interface AuthCardProps {
    title: string;
    subtitle?: React.ReactNode;
    children: React.ReactNode;
    footer?: React.ReactNode;
}

/** What an account is for: features the product really has, said plainly. */
const reasons = [
    'Book tickets or a time slot in a few steps.',
    'Pay online and see payments and refunds with each booking.',
    'Show a QR ticket at the door, one for each person.',
    'Publish your own events and check people in.',
];

const styles: Record<string, SxProps<Theme>> = {
    frame: {
        display: 'grid',
        gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: 'minmax(0, 1fr) minmax(0, 1fr)' },
        maxWidth: { xs: 480, md: 1040 },
        mx: 'auto',
        py: { xs: 0, sm: 2, md: 4 },
        alignItems: 'stretch',
    },
    form: {
        p: { xs: 3, sm: 5 },
        borderRadius: { xs: `${radius.xl}px`, md: `${radius.xl}px 0 0 ${radius.xl}px` },
        borderRight: { md: 0 },
        display: 'flex',
        flexDirection: 'column',
        justifyContent: 'center',
    },
    // Desktop only: the dark half of the ticket, torn along a dashed edge.
    aside: {
        display: { xs: 'none', md: 'flex' },
        flexDirection: 'column',
        justifyContent: 'space-between',
        gap: 6,
        p: 6,
        // A step darker than the form half, so the two read apart in dark mode too.
        bgcolor: 'background.default',
        color: 'text.primary',
        borderRadius: `0 ${radius.xl}px ${radius.xl}px 0`,
        border: 1,
        borderColor: 'divider',
        borderLeft: '1px dashed',
        borderLeftColor: 'divider',
    },
};

/** The sign-in and account-recovery screens: the form, beside what an account gives you. */
export const AuthCard: React.FC<AuthCardProps> = ({ title, subtitle, children, footer }) => (
    <Box sx={styles.frame}>
        <Paper variant='outlined' sx={styles.form}>
            <Stack spacing={3} sx={{ width: '100%', maxWidth: 400, mx: 'auto' }}>
                <Stack spacing={1}>
                    <Typography variant='h2' component='h1'>
                        {title}
                    </Typography>
                    {subtitle ? (
                        <Typography color='text.secondary' component='div'>
                            {subtitle}
                        </Typography>
                    ) : null}
                </Stack>
                {children}
                {footer ? (
                    <Typography variant='body2' color='text.secondary' component='div'>
                        {footer}
                    </Typography>
                ) : null}
            </Stack>
        </Paper>
        <Box className='dark' sx={styles.aside}>
            <TicketGlyph size={32} />
            <Box>
                <Typography
                    component='p'
                    sx={{
                        fontFamily: fonts.serif,
                        fontSize: 'clamp(2rem, 1rem + 2vw, 2.75rem)',
                        lineHeight: 1.08,
                        letterSpacing: '-0.015em',
                        textWrap: 'balance',
                        mb: 3,
                    }}
                >
                    Every event you go to, in one place.
                </Typography>
                <Box
                    component='ul'
                    sx={{ m: 0, p: 0, listStyle: 'none', display: 'grid', gap: 1.5 }}
                >
                    {reasons.map((r) => (
                        <Box
                            component='li'
                            key={r}
                            sx={{
                                pl: 2.5,
                                position: 'relative',
                                color: 'text.secondary',
                                '&::before': {
                                    content: '""',
                                    position: 'absolute',
                                    left: 0,
                                    top: '0.6em',
                                    width: 8,
                                    borderTop: '2px solid',
                                    borderColor: 'primary.main',
                                },
                            }}
                        >
                            {r}
                        </Box>
                    ))}
                </Box>
            </Box>
        </Box>
    </Box>
);

export default AuthCard;
