import type {
    BookingModel,
    CategoryRef,
    EventFormat,
    EventInstant,
    EventMode,
    EventStatus,
    MeetingPlatform,
    Media,
    OrganizerProfile,
    Venue,
} from '~features/organizer/types';

export type EventBookingState =
    'Open' | 'NotPublished' | 'NotYetOpen' | 'Closed' | 'Cancelled' | 'Ended';
export type SaleState =
    | 'OnSale'
    | 'NotYetOnSale'
    | 'SalesEnded'
    | 'SoldOut'
    | 'Paused'
    | 'Closed'
    | 'Cancelled'
    | 'NotPublic';

/** GET /events/{id}/availability (public): what can be booked right now. */
export interface EventAvailability {
    eventId: string;
    status: EventStatus;
    bookingState: EventBookingState;
    isBookable: boolean;
    bookingOpensAt: EventInstant | null;
    bookingClosesAt: EventInstant;
    bookingModel: BookingModel;
    /** Null when the event has no overall limit. */
    placesLeft: number | null;
    tickets: {
        id: string;
        name: string;
        description: string | null;
        price: number;
        currencyCode: string;
        isFree: boolean;
        placesLeft: number | null;
        minPerOrder: number;
        maxPerOrder: number;
        salesStartAt: EventInstant | null;
        salesEndAt: EventInstant | null;
        saleState: SaleState;
    }[];
    slots: {
        id: string;
        name: string;
        description: string | null;
        room: string | null;
        hostName: string | null;
        startsAt: EventInstant;
        endsAt: EventInstant;
        price: number | null;
        currencyCode: string | null;
        placesLeft: number | null;
        minPerOrder: number;
        maxPerOrder: number;
        saleState: SaleState;
        cancellationReason: string | null;
    }[];
    checkedAtUtc: string;
}

/** One event in public lists (backend EventCardResponse). Public data only. */
export interface EventCard {
    id: string;
    slug: string;
    title: string;
    summary: string | null;
    category: CategoryRef;
    format: EventFormat;
    mode: EventMode;
    timeZoneId: string;
    startsAt: EventInstant;
    endsAt: EventInstant;
    city: string | null;
    countryCode: string | null;
    coverImageUrl: string | null;
    /** Cheapest public ticket or slot; null when none is set up. */
    fromPrice: number | null;
    currencyCode: string | null;
    /** Indicative: something could be booked when the list was made. */
    hasAvailability: boolean;
    organizerName: string | null;
}

/** GET /events/{slug}: the public event page. Never contains join details. */
export interface PublicEvent {
    id: string;
    slug: string;
    title: string;
    status: EventStatus;
    cancellationReason: string | null;
    summary: string | null;
    description: string | null;
    category: CategoryRef;
    format: EventFormat;
    mode: EventMode;
    timeZoneId: string;
    startsAt: EventInstant;
    endsAt: EventInstant;
    bookingOpensAt: EventInstant | null;
    bookingClosesAt: EventInstant | null;
    capacity: number | null;
    bookingModel: BookingModel;
    venue: Venue | null;
    online: { platform: MeetingPlatform; joinDetailsSharedAfterBooking: boolean } | null;
    coverImage: Media | null;
    gallery: Media[];
    policy: {
        attendeeCancellationAllowed: boolean;
        cancellationDeadlineHours: number | null;
        refundPercent: number;
        terms: string | null;
        summary: string;
    } | null;
    organizer: { id: string; displayName: string; logoUrl: string | null } | null;
}

/** GET /organizers/{id}: an organizer's public profile. */
export type PublicOrganizer = Omit<OrganizerProfile, 'updatedAtUtc'>;

export type EventListing = 'featured' | 'upcoming' | 'popular';
export type OrganizerEventsPeriod = 'upcoming' | 'past';
export type PriceFilter = 'free' | 'paid';

/** GET /events query parameters, as the API takes them. */
export interface EventSearchQuery {
    q?: string;
    category?: string;
    from?: string;
    to?: string;
    city?: string;
    country?: string;
    mode?: string;
    price?: PriceFilter;
    available?: boolean;
    page?: number;
    pageSize?: number;
}
