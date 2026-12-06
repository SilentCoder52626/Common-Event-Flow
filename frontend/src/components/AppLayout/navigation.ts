import { linkOptions, type LinkOptions } from '@tanstack/react-router';

export interface NavItem {
    label: string;
    /** Checked against the route it points at, search params included. */
    link: LinkOptions;
}

export interface NavGroup {
    name: string;
    items: NavItem[];
}

/**
 * Where people can go, by the job it serves. The phone menu and the footer both read from here,
 * so the two never disagree. Signed-in destinations are listed separately; their routes would
 * send a visitor to sign in anyway, so visitors are not shown them.
 */
export const discoverGroup: NavGroup = {
    name: 'Discover',
    items: [
        { label: 'Explore events', link: linkOptions({ to: '/events' }) },
        { label: 'Free events', link: linkOptions({ to: '/events', search: { price: 'free' } }) },
        {
            label: 'Bookable now',
            link: linkOptions({ to: '/events', search: { available: true } }),
        },
    ],
};

export const memberGroups: NavGroup[] = [
    {
        name: 'Your plans',
        items: [
            { label: 'My bookings', link: linkOptions({ to: '/bookings' }) },
            { label: 'My tickets', link: linkOptions({ to: '/tickets' }) },
            { label: 'Notifications', link: linkOptions({ to: '/notifications' }) },
        ],
    },
    {
        name: 'Organize',
        items: [
            { label: 'My events', link: linkOptions({ to: '/organizer/events' }) },
            { label: 'Create an event', link: linkOptions({ to: '/organizer/events/new' }) },
        ],
    },
];

export const accountGroup = (admin: boolean): NavGroup => ({
    name: 'Account',
    items: [
        { label: 'Your account', link: linkOptions({ to: '/account' }) },
        ...(admin ? [{ label: 'Administration', link: linkOptions({ to: '/admin' }) }] : []),
    ],
});
