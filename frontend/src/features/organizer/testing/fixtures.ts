import type { EventSlot, OrganizerEvent, OrganizerProfile, TicketType } from '../types';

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

/** "Early Bird", NPR 500, 50 places, sales until 1 Mar 2027 23:59 Kathmandu. */
export const ticket = (overrides: Partial<TicketType> = {}): TicketType => ({
    id: 'ticket-1',
    name: 'Early Bird',
    description: null,
    price: 500,
    currencyCode: 'NPR',
    isFree: false,
    isComplimentary: false,
    allocatedQuantity: 50,
    minPerOrder: 1,
    maxPerOrder: 10,
    salesStartAt: null,
    salesEndAt: { utc: '2027-03-01T18:14:00Z', local: '2027-03-01T23:59:00+05:45' },
    status: 'Active',
    sortOrder: 0,
    inventory: { reserved: 0, confirmed: 0, available: 50 },
    version: 't1',
    ...overrides,
});

/** "Workshop A", 10:00-12:00 on 10 Apr 2027 in Kathmandu (inside draftEvent), 25 places, NPR 300. */
export const slot = (overrides: Partial<EventSlot> = {}): EventSlot => ({
    id: 'slot-1',
    name: 'Workshop A',
    description: null,
    room: 'Hall B',
    hostName: 'Asha Rai',
    startsAt: { utc: '2027-04-10T04:15:00Z', local: '2027-04-10T10:00:00+05:45' },
    endsAt: { utc: '2027-04-10T06:15:00Z', local: '2027-04-10T12:00:00+05:45' },
    capacity: 25,
    price: 300,
    currencyCode: 'NPR',
    minPerOrder: 1,
    maxPerOrder: 10,
    salesStartAt: null,
    salesEndAt: null,
    status: 'Open',
    cancellationReason: null,
    inventory: { reserved: 0, confirmed: 0, available: 25 },
    version: 's1',
    ...overrides,
});
