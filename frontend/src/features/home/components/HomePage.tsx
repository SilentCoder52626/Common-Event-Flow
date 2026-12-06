import CalendarMonthOutlined from '@mui/icons-material/CalendarMonthOutlined';
import { Box, Button, Chip, type ChipProps, Stack, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import { useColorScheme } from '@mui/material/styles';
import { useQuery } from '@tanstack/react-query';
import { createLink, Link, useNavigate } from '@tanstack/react-router';
import React from 'react';
import { ButtonLink } from '~components/ButtonLink/ButtonLink';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { EmptyState } from '~components/EmptyState/EmptyState';
import { catalogApi, catalogQueryKeys } from '~features/catalog/api/catalogApi';
import { eventsApi, eventsQueryKeys } from '~features/events/api/eventsApi';
import { EventCardGrid, EventCardGridSkeleton } from '~features/events/components/EventCardGrid';
import { EventSearchBox } from '~features/events/components/EventSearchBox';
import { cardPlace, cardPrice } from '~features/events/helpers/eventDisplay';
import { formatEventShort } from '~features/organizer/helpers/eventTime';
import type { EventListing } from '~features/events/types';
import { fonts, radius } from '@/theme/tokens';

/** A chip that is a real link (an anchor, not a button), so it can be opened in a new tab. */
const ChipLink = createLink(
    React.forwardRef<HTMLAnchorElement, ChipProps<'a'>>((props, ref) => (
        <Chip component='a' clickable ref={ref} {...props} />
    )),
);

const HOME_LIST_SIZE = 6;

const sections: {
    listing: EventListing;
    title: string;
    description: string;
    emptyText: string | null;
}[] = [
    {
        listing: 'featured',
        title: 'Featured',
        description: 'Picked out for you this week.',
        emptyText: null,
    },
    {
        listing: 'upcoming',
        title: 'Coming up',
        description: 'The next events you can still book.',
        emptyText: 'No upcoming events yet. Check back soon.',
    },
    {
        listing: 'popular',
        title: 'Popular',
        description: 'What people are booking most.',
        emptyText: null,
    },
];

const NOTCH = 18;

const styles: Record<string, SxProps<Theme>> = {
    // The hero follows the page's scheme and is notched where the stub tears off, like a ticket.
    hero: {
        position: 'relative',
        bgcolor: 'background.paper',
        color: 'text.primary',
        borderRadius: `${radius.xl}px`,
        border: 1,
        borderColor: 'divider',
        px: { xs: 2.5, sm: 5, md: 7 },
        pt: { xs: 5, sm: 7, md: 9 },
        pb: { xs: 3, sm: 4 },
        overflow: 'hidden',
    },
    display: {
        fontFamily: fonts.serif,
        fontWeight: 400,
        fontSize: 'clamp(2.5rem, 1.5rem + 4.2vw, 4.75rem)',
        lineHeight: 1,
        letterSpacing: '-0.025em',
        maxWidth: '14ch',
    },
    // Full-bleed tear line with a notch cut at each end, in the page's own colour.
    stub: {
        position: 'relative',
        mt: { xs: 5, md: 7 },
        mx: { xs: -2.5, sm: -5, md: -7 },
        px: { xs: 2.5, sm: 5, md: 7 },
        pt: 3,
        borderTop: '1px dashed',
        borderColor: 'divider',
        '&::before, &::after': {
            content: '""',
            position: 'absolute',
            top: -NOTCH,
            width: NOTCH * 2,
            height: NOTCH * 2,
            borderRadius: '50%',
            bgcolor: 'var(--ef-page-bg)',
        },
        '&::before': { left: -NOTCH - 1 },
        '&::after': { right: -NOTCH - 1 },
    },
};

/** One home-page list. Featured and popular hide themselves when they have nothing to show. */
const ListingSection: React.FC<(typeof sections)[number]> = ({
    listing,
    title,
    description,
    emptyText,
}) => {
    const { data, error, isPending } = useQuery({
        queryKey: eventsQueryKeys.listing(listing),
        queryFn: () => eventsApi.list(listing, HOME_LIST_SIZE),
    });
    if (data && data.length === 0 && emptyText === null) return null;

    const headingId = `home-${listing}`;
    return (
        <Stack component='section' spacing={3} aria-labelledby={headingId}>
            <Stack direction='row' alignItems='flex-end' justifyContent='space-between' spacing={2}>
                <Box>
                    <Typography id={headingId} variant='h2'>
                        {title}
                    </Typography>
                    <Typography color='text.secondary' sx={{ mt: 0.75 }}>
                        {description}
                    </Typography>
                </Box>
                {listing === 'upcoming' ? (
                    <Button
                        component={Link}
                        to='/events'
                        variant='outlined'
                        sx={{ flexShrink: 0, display: { xs: 'none', sm: 'inline-flex' } }}
                    >
                        See all events
                    </Button>
                ) : null}
            </Stack>
            {isPending ? (
                <EventCardGridSkeleton />
            ) : error ? (
                <ApiErrorAlert error={error} />
            ) : data.length === 0 ? (
                <EmptyState
                    level={3}
                    live
                    icon={<CalendarMonthOutlined />}
                    title={emptyText ?? ''}
                    description='New events appear here as soon as organizers publish them.'
                />
            ) : (
                <>
                    <EventCardGrid events={data} label={`${title} events`} />
                    {listing === 'upcoming' ? (
                        <Button
                            component={Link}
                            to='/events'
                            variant='outlined'
                            sx={{
                                display: { xs: 'inline-flex', sm: 'none' },
                                alignSelf: 'stretch',
                            }}
                        >
                            See all events
                        </Button>
                    ) : null}
                </>
            )}
        </Stack>
    );
};

/**
 * Desktop only: the next bookable event, printed as a ticket on the hero. It reads the same
 * cached list as "Coming up" below, so it costs no extra request, and shows nothing until there is
 * a real event to show.
 */
const UpNextTicket: React.FC = () => {
    // Printed in the opposite scheme to the page, so it stands out on the hero either way. MUI
    // defines each palette on a `.light` / `.dark` class, so the class alone switches it.
    const { mode, systemMode } = useColorScheme();
    const pageDark = (mode === 'system' ? systemMode : mode) === 'dark';
    const { data } = useQuery({
        queryKey: eventsQueryKeys.listing('upcoming'),
        queryFn: () => eventsApi.list('upcoming', HOME_LIST_SIZE),
    });
    const next = data?.[0];
    if (!next) return null;
    const price = cardPrice(next);
    return (
        <Box
            className={pageDark ? 'light' : 'dark'}
            sx={{
                display: { xs: 'none', md: 'flex' },
                flexDirection: 'column',
                width: 300,
                flexShrink: 0,
                alignSelf: 'flex-end',
                bgcolor: 'background.paper',
                color: 'text.primary',
                borderRadius: `${radius.lg}px`,
                boxShadow: 4,
                overflow: 'hidden',
            }}
        >
            <Box sx={{ p: 3, pb: 2.5 }}>
                <Typography variant='body2' color='secondary' sx={{ fontWeight: 600 }}>
                    Up next
                </Typography>
                <Typography
                    component='p'
                    sx={{ fontFamily: fonts.serif, fontSize: '1.75rem', lineHeight: 1.15, mt: 1 }}
                >
                    {next.title}
                </Typography>
                <Typography variant='body2' color='text.secondary' sx={{ mt: 1.5 }}>
                    {formatEventShort(next.startsAt.utc, next.timeZoneId)}
                </Typography>
                <Typography variant='body2' color='text.secondary'>
                    {cardPlace(next)}
                </Typography>
            </Box>
            <Stack
                direction='row'
                alignItems='center'
                justifyContent='space-between'
                spacing={1}
                sx={{ mx: 3, py: 2, borderTop: '1px dashed', borderColor: 'divider' }}
            >
                <Typography sx={{ fontWeight: 600, fontSize: '0.9375rem' }} noWrap>
                    {price ?? ''}
                </Typography>
                <ButtonLink
                    to='/events/$slug'
                    params={{ slug: next.slug }}
                    variant='contained'
                    size='small'
                    aria-label={`View ${next.title}`}
                >
                    View event
                </ButtonLink>
            </Stack>
        </Box>
    );
};

/** Discovery home: search, categories, and the featured, upcoming and popular lists. */
export const HomePage: React.FC = () => {
    const navigate = useNavigate();
    const categories = useQuery({
        queryKey: catalogQueryKeys.categories,
        queryFn: catalogApi.listCategories,
        staleTime: 30 * 60_000,
    });

    return (
        <Stack
            spacing={{ xs: 7, md: 10 }}
            sx={{ '--ef-page-bg': 'var(--mui-palette-background-default)' }}
        >
            <Box component='section' aria-labelledby='home-hero' sx={styles.hero}>
                <Stack direction='row' spacing={6} justifyContent='space-between'>
                    <Stack spacing={{ xs: 2.5, md: 3 }} sx={{ minWidth: 0 }}>
                        <Typography id='home-hero' variant='h1' sx={styles.display}>
                            Find events. Book your place.
                        </Typography>
                        <Typography
                            color='text.secondary'
                            sx={{ fontSize: { md: '1.125rem' }, maxWidth: '48ch' }}
                        >
                            Conferences, workshops, webinars and appointments, all in one place.
                            Pick your tickets or a time, pay securely, and keep every booking
                            together.
                        </Typography>
                        <Box sx={{ pt: { xs: 1, md: 2 } }}>
                            <EventSearchBox
                                onSearch={(q) => void navigate({ to: '/events', search: { q } })}
                            />
                        </Box>
                    </Stack>
                    <UpNextTicket />
                </Stack>
                {categories.data && categories.data.length > 0 ? (
                    <Box sx={styles.stub}>
                        <Stack
                            component='nav'
                            aria-label='Browse by category'
                            direction='row'
                            spacing={1}
                            useFlexGap
                            sx={{
                                // Phones: one row that scrolls sideways, instead of a tall block of chips.
                                flexWrap: { xs: 'nowrap', sm: 'wrap' },
                                overflowX: { xs: 'auto', sm: 'visible' },
                                mx: { xs: -2.5, sm: 0 },
                                px: { xs: 2.5, sm: 0 },
                                position: 'relative',
                                zIndex: 1,
                                pb: { xs: 0.5, sm: 0 },
                                scrollbarWidth: 'none',
                            }}
                        >
                            {categories.data.map((c) => (
                                <ChipLink
                                    key={c.id}
                                    label={c.name}
                                    variant='outlined'
                                    to='/events'
                                    search={{ category: c.slug }}
                                    sx={{ flexShrink: 0, height: 36, px: 0.5 }}
                                />
                            ))}
                        </Stack>
                    </Box>
                ) : null}
            </Box>

            {sections.map((s) => (
                <ListingSection key={s.listing} {...s} />
            ))}
        </Stack>
    );
};

export default HomePage;
