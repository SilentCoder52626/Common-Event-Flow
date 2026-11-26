import type { OrganizerEvent, OrganizerProfile } from '../types';

/** A draft as the API returns it: 10 Apr 2027, 10:00-16:00 in Kathmandu. */
export const draftEvent = (overrides: Partial<OrganizerEvent> = {}): OrganizerEvent => ({
    id: 'event-new',
    slug: 'design-sprint-xyz789',
    title: 'Design Sprint',
    summary: null,
    description: null,
    category: { id: 'cat-tech', name: 'Technology', slug: 'technology' },
    format: 'Workshop',
    mode: 'Physical',
    status: 'Draft',
    timeZoneId: 'Asia/Kathmandu',
    startsAt: { utc: '2027-04-10T04:15:00Z', local: '2027-04-10T10:00:00+05:45' },
    endsAt: { utc: '2027-04-10T10:15:00Z', local: '2027-04-10T16:00:00+05:45' },
    bookingOpensAt: null,
    bookingClosesAt: null,
    capacity: 30,
    bookingModel: 'TicketsOnly',
    slotCapacityPolicy: 'SharedEventCapacity',
    venue: null,
    online: null,
    coverImage: null,
    gallery: [],
    missingForPublish: [
        'Add the venue.',
        'Add at least one ticket type that is on sale (status Active).',
    ],
    nextStatuses: ['Published', 'Cancelled'],
    publishedAtUtc: null,
    cancelledAtUtc: null,
    cancellationReason: null,
    createdAtUtc: '2026-11-26T10:00:00Z',
    updatedAtUtc: null,
    version: 'v1',
    ...overrides,
});

export const technology = {
    id: 'cat-tech',
    name: 'Technology',
    slug: 'technology',
    description: null,
};

export const organizerProfile: OrganizerProfile = {
    id: 'org-1',
    displayName: 'KTM Design Guild',
    description: null,
    logoUrl: null,
    publicEmail: null,
    publicPhone: null,
    websiteUrl: null,
    socialLinks: [],
    memberSince: '2026-11-01T10:00:00Z',
    updatedAtUtc: null,
};
