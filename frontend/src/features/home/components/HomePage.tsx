import { Alert, Button, Chip, type ChipProps, Stack, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { createLink, Link, useNavigate } from '@tanstack/react-router';
import React from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { catalogApi, catalogQueryKeys } from '~features/catalog/api/catalogApi';
import { eventsApi, eventsQueryKeys } from '~features/events/api/eventsApi';
import { EventCardGrid, EventCardGridSkeleton } from '~features/events/components/EventCardGrid';
import { EventSearchBox } from '~features/events/components/EventSearchBox';
import type { EventListing } from '~features/events/types';

/** A chip that is a real link (an anchor, not a button), so it can be opened in a new tab. */
const ChipLink = createLink(
    React.forwardRef<HTMLAnchorElement, ChipProps<'a'>>((props, ref) => (
        <Chip component='a' clickable ref={ref} {...props} />
    )),
);

const HOME_LIST_SIZE = 6;

const sections: { listing: EventListing; title: string; emptyText: string | null }[] = [
    { listing: 'featured', title: 'Featured', emptyText: null },
    {
        listing: 'upcoming',
        title: 'Coming up',
        emptyText: 'No upcoming events yet. Check back soon.',
    },
    { listing: 'popular', title: 'Popular', emptyText: null },
];

/** One home-page list. Featured and popular hide themselves when they have nothing to show. */
const ListingSection: React.FC<(typeof sections)[number]> = ({ listing, title, emptyText }) => {
    const { data, error, isPending } = useQuery({
        queryKey: eventsQueryKeys.listing(listing),
        queryFn: () => eventsApi.list(listing, HOME_LIST_SIZE),
    });
    if (data && data.length === 0 && emptyText === null) return null;

    const headingId = `home-${listing}`;
    return (
        <Stack component='section' spacing={2} aria-labelledby={headingId}>
            <Stack direction='row' alignItems='baseline' justifyContent='space-between'>
                <Typography id={headingId} variant='h4' component='h2'>
                    {title}
                </Typography>
                {listing === 'upcoming' ? (
                    <Button component={Link} to='/events'>
                        See all events
                    </Button>
                ) : null}
            </Stack>
            {isPending ? (
                <EventCardGridSkeleton />
            ) : error ? (
                <ApiErrorAlert error={error} />
            ) : data.length === 0 ? (
                <Alert severity='info' role='status'>
                    {emptyText}
                </Alert>
            ) : (
                <EventCardGrid events={data} label={`${title} events`} />
            )}
        </Stack>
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
        <Stack spacing={6}>
            <Stack spacing={2.5} sx={{ maxWidth: 760 }}>
                <Typography variant='h1'>Find events. Book your place.</Typography>
                <Typography variant='body1' color='text.secondary'>
                    Conferences, workshops, webinars and appointments, all in one place.
                </Typography>
                <EventSearchBox onSearch={(q) => void navigate({ to: '/events', search: { q } })} />
                {categories.data && categories.data.length > 0 ? (
                    <Stack
                        component='nav'
                        aria-label='Browse by category'
                        direction='row'
                        spacing={1}
                        flexWrap='wrap'
                        useFlexGap
                    >
                        {categories.data.map((c) => (
                            <ChipLink
                                key={c.id}
                                label={c.name}
                                variant='outlined'
                                to='/events'
                                search={{ category: c.slug }}
                            />
                        ))}
                    </Stack>
                ) : null}
            </Stack>

            {sections.map((s) => (
                <ListingSection key={s.listing} {...s} />
            ))}
        </Stack>
    );
};

export default HomePage;
