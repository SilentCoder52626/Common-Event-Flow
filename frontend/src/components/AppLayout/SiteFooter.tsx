import { Box, Container, Stack, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import React, { useId } from 'react';
import { useAuth } from '@/hooks/useAuth';
import { TextLink } from '~components/TextLink/TextLink';
import { TicketGlyph } from './BrandMark';
import { discoverGroup, memberGroups, type NavGroup } from './navigation';

const styles: Record<string, SxProps<Theme>> = {
    root: {
        mt: 'auto',
        borderTop: 1,
        borderColor: 'divider',
        bgcolor: 'background.paper',
        displayPrint: 'none', // printed pages (a ticket) carry only their content
    },
    grid: {
        display: 'grid',
        gap: { xs: 4, md: 6 },
        gridTemplateColumns: {
            xs: '1fr',
            sm: 'repeat(2, minmax(0, 1fr))',
            md: '1.4fr repeat(3, minmax(0, 1fr))',
        },
        py: { xs: 5, md: 7 },
    },
    groupName: { fontWeight: 600, fontSize: '0.8125rem', color: 'text.primary', mb: 1.5 },
    list: { listStyle: 'none', m: 0, p: 0, display: 'grid', gap: 1 },
    link: {
        color: 'text.secondary',
        fontSize: '0.9375rem',
        textDecoration: 'none',
        // Comfortable to tap without spreading the list out on desktop.
        display: 'inline-block',
        py: { xs: 0.5, md: 0 },
        '&:hover': { color: 'text.primary', textDecoration: 'underline' },
    },
    legal: {
        py: 3,
        borderTop: 1,
        borderColor: 'divider',
        color: 'text.secondary',
    },
};

const FooterGroup: React.FC<{ group: NavGroup }> = ({ group }) => {
    const id = useId();
    return (
        <Box>
            <Typography id={id} sx={styles.groupName}>
                {group.name}
            </Typography>
            <Box component='ul' aria-labelledby={id} sx={styles.list}>
                {group.items.map((item) => (
                    <li key={item.label}>
                        <TextLink {...item.link} sx={styles.link}>
                            {item.label}
                        </TextLink>
                    </li>
                ))}
            </Box>
        </Box>
    );
};

/** Site footer: what the product is, and where to go from here. */
export const SiteFooter: React.FC = () => {
    const { user } = useAuth();
    const groups = user ? [discoverGroup, ...memberGroups] : [discoverGroup];
    return (
        <Box component='footer' sx={styles.root}>
            <Container maxWidth='lg'>
                <Box component='nav' aria-label='Footer' sx={styles.grid}>
                    <Stack spacing={1.5} sx={{ maxWidth: 320 }}>
                        <TicketGlyph size={24} />
                        <Typography variant='body2' color='text.secondary'>
                            Conferences, workshops, webinars and appointments. Find one, pick your
                            tickets or time, and keep everything you booked in one place.
                        </Typography>
                    </Stack>
                    {groups.map((g) => (
                        <FooterGroup key={g.name} group={g} />
                    ))}
                </Box>
                <Typography variant='body2' sx={styles.legal}>
                    © {new Date().getFullYear()} CommonEventFlow
                </Typography>
            </Container>
        </Box>
    );
};

export default SiteFooter;
