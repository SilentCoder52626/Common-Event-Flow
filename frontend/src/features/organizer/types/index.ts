import type { AttendeeDetailsMode, AttendeeQuestion, QuestionType } from '~features/bookings/types';
/** Mirrors the backend enums, which travel as their names (JsonStringEnumConverter). */
export type EventStatus = 'Draft' | 'Published' | 'Unpublished' | 'Cancelled' | 'Completed';
/** Hidden: out of search and listings, still bookable by link. Suspended: off the public site, not bookable. */
export type EventModeration = 'None' | 'Hidden' | 'Suspended';
export type EventFormat =
    | 'Conference'
    | 'Workshop'
    | 'Seminar'
    | 'Webinar'
    | 'Training'
    | 'Appointment'
    | 'Community'
    | 'Other';
export type EventMode = 'Physical' | 'Online' | 'Hybrid';
export type BookingModel = 'TicketsOnly' | 'SlotsOnly' | 'TicketsAndSlots';
export type SlotCapacityPolicy = 'SharedEventCapacity' | 'IndependentSessions';
export type MeetingPlatform = 'Zoom' | 'GoogleMeet' | 'MicrosoftTeams' | 'YouTubeLive' | 'Other';

/** A moment shown both as UTC and as wall-clock time in the event's zone (ISO strings). */
export interface EventInstant {
    utc: string;
    local: string;
}

export interface CategoryRef {
    id: string;
    name: string;
    slug: string;
}

export interface Venue {
    venueName: string;
    addressLine: string;
    city: string;
    region: string | null;
    countryCode: string;
    latitude: number | null;
    longitude: number | null;
    instructions: string | null;
}

export interface OnlineAccess {
    platform: MeetingPlatform;
    joinUrl: string | null;
    joinInstructions: string | null;
}

export interface Media {
    id: string;
    url: string;
    width: number;
    height: number;
    contentType: string;
}

/** GET /organizer/events/{id} (backend OrganizerEventResponse). Organizer-only fields included. */
export interface OrganizerEvent {
    id: string;
    slug: string;
    title: string;
    summary: string | null;
    description: string | null;
    category: CategoryRef;
    format: EventFormat;
    mode: EventMode;
    status: EventStatus;
    timeZoneId: string;
    startsAt: EventInstant;
    endsAt: EventInstant;
    bookingOpensAt: EventInstant | null;
    bookingClosesAt: EventInstant | null;
    capacity: number | null;
    bookingModel: BookingModel;
    slotCapacityPolicy: SlotCapacityPolicy;
    venue: Venue | null;
    online: OnlineAccess | null;
    coverImage: Media | null;
    gallery: Media[];
    /** The current cancellation and refund policy (bookings keep the version they were made under). */
    policy: EventPolicy | null;
    /** Everything that still blocks publishing, as sentences for the organizer. */
    missingForPublish: string[];
    nextStatuses: EventStatus[];
    publishedAtUtc: string | null;
    cancelledAtUtc: string | null;
    cancellationReason: string | null;
    /** An administrator's hold (FR-ADM-03), with the reason they gave. */
    moderation: EventModeration;
    moderationReason: string | null;
    createdAtUtc: string;
    updatedAtUtc: string | null;
    /** Send back with edits; a stale one gets 409 STALE_VERSION. */
    version: string;
}

/** GET /organizer/events item. */
export interface OrganizerEventSummary {
    id: string;
    slug: string;
    title: string;
    status: EventStatus;
    mode: EventMode;
    categoryName: string;
    timeZoneId: string;
    startsAt: EventInstant;
}

export interface Page<T> {
    items: T[];
    page: number;
    pageSize: number;
    totalCount: number;
    totalPages: number;
    hasNextPage: boolean;
}

/**
 * POST /organizer/events. Dates are wall-clock times in `timeZoneId` without an offset, exactly as
 * an `<input type="datetime-local">` produces them (e.g. "2027-03-20T18:00").
 */
export interface CreateEventRequest {
    title: string;
    summary: string | null;
    description: string | null;
    categoryId: string;
    format: EventFormat;
    mode: EventMode;
    timeZoneId: string;
    startsAtLocal: string;
    endsAtLocal: string;
    bookingOpensAtLocal: string | null;
    bookingClosesAtLocal: string | null;
    capacity: number | null;
    bookingModel: BookingModel;
    slotCapacityPolicy: SlotCapacityPolicy | null;
}

/** PUT /organizer/events/{id}: the details (location has its own call) plus the version last read. */
export interface UpdateEventRequest extends Omit<CreateEventRequest, 'mode'> {
    version: string;
}

export interface VenueRequest {
    venueName: string;
    addressLine: string;
    city: string;
    region: string | null;
    countryCode: string;
    latitude: number | null;
    longitude: number | null;
    instructions: string | null;
}

export interface OnlineAccessRequest {
    platform: MeetingPlatform;
    joinUrl: string | null;
    joinInstructions: string | null;
}

/** PUT /organizer/events/{id}/location: replaces mode, venue and online access together. */
export interface SetLocationRequest {
    mode: EventMode;
    venue: VenueRequest | null;
    online: OnlineAccessRequest | null;
}

export type SocialPlatform =
    'Facebook' | 'Instagram' | 'X' | 'LinkedIn' | 'YouTube' | 'TikTok' | 'Other';

/** GET /organizers/me (backend OwnOrganizerResponse). Shown publicly on event pages. */
export interface OrganizerProfile {
    id: string;
    displayName: string;
    description: string | null;
    logoUrl: string | null;
    publicEmail: string | null;
    publicPhone: string | null;
    websiteUrl: string | null;
    socialLinks: { platform: SocialPlatform; url: string }[];
    memberSince: string;
    updatedAtUtc: string | null;
}

export interface OrganizerProfileRequest {
    displayName: string;
    description: string | null;
    logoUrl: string | null;
    publicEmail: string | null;
    publicPhone: string | null;
    websiteUrl: string | null;
    socialLinks: { platform: SocialPlatform; url: string }[];
}

export type TicketStatus = 'Active' | 'Paused' | 'Hidden' | 'Inactive';

/** Live counters: held by unpaid bookings, confirmed, and still bookable (null = no limit). */
export interface InventoryCounts {
    reserved: number;
    confirmed: number;
    available: number | null;
}

/** GET /organizer/events/{id}/tickets item (backend TicketTypeResponse). */
export interface TicketType {
    id: string;
    name: string;
    description: string | null;
    price: number;
    currencyCode: string;
    isFree: boolean;
    isComplimentary: boolean;
    allocatedQuantity: number;
    minPerOrder: number;
    maxPerOrder: number;
    salesStartAt: EventInstant | null;
    salesEndAt: EventInstant | null;
    status: TicketStatus;
    sortOrder: number;
    inventory: InventoryCounts;
    version: string;
}

/** POST/PUT ticket body. Sale times are wall-clock times in the event's zone (no offset). */
export interface TicketRequest {
    name: string;
    description: string | null;
    price: number;
    currencyCode: string;
    allocatedQuantity: number;
    minPerOrder: number | null;
    maxPerOrder: number | null;
    salesStartAtLocal: string | null;
    salesEndAtLocal: string | null;
    status: TicketStatus;
    isComplimentary: boolean;
}

export type SlotStatus = 'Open' | 'Closed' | 'Cancelled';

/** GET /organizer/events/{id}/slots item (backend SlotResponse). */
export interface EventSlot {
    id: string;
    name: string;
    description: string | null;
    room: string | null;
    hostName: string | null;
    startsAt: EventInstant;
    endsAt: EventInstant;
    capacity: number;
    /** Slot-only events: the slot's price. Ticket-and-slot events: null (the ticket sets it). */
    price: number | null;
    currencyCode: string | null;
    minPerOrder: number;
    maxPerOrder: number;
    salesStartAt: EventInstant | null;
    salesEndAt: EventInstant | null;
    status: SlotStatus;
    cancellationReason: string | null;
    inventory: InventoryCounts;
    version: string;
}

/** POST/PUT slot body. Times are wall-clock times in the event's zone (no offset). */
export interface SlotRequest {
    name: string;
    description: string | null;
    room: string | null;
    hostName: string | null;
    startsAtLocal: string;
    endsAtLocal: string;
    capacity: number;
    price: number | null;
    currencyCode: string | null;
    minPerOrder: number | null;
    maxPerOrder: number | null;
    salesStartAtLocal: string | null;
    salesEndAtLocal: string | null;
    status: Exclude<SlotStatus, 'Cancelled'>;
}

/** The event's cancellation and refund policy (backend EventPolicyResponse). */
export interface EventPolicy {
    id: string;
    /** Increases with every change; send it back when changing the policy. */
    version: number;
    attendeeCancellationAllowed: boolean;
    cancellationDeadlineHours: number | null;
    refundPercent: number;
    organizerMayCancelBookings: boolean;
    releaseInventoryOnCancellation: boolean;
    terms: string | null;
    /** One sentence for attendees, e.g. "Cancellation allowed until 24 hours before…". */
    summary: string;
    createdAtUtc: string;
}

export interface PolicyRequest {
    version: number;
    attendeeCancellationAllowed: boolean;
    cancellationDeadlineHours: number | null;
    refundPercent: number;
    organizerMayCancelBookings: boolean;
    releaseInventoryOnCancellation: boolean;
    terms: string | null;
}

/** GET/PUT /organizer/events/{id}/attendee-form. Version "0": never saved (the default form). */
export interface OrganizerAttendeeForm {
    eventId: string;
    attendeeDetails: AttendeeDetailsMode;
    questions: AttendeeQuestion[];
    /** Removed after people answered them; kept so those answers stay meaningful. */
    retiredQuestions: AttendeeQuestion[];
    version: string;
}

export interface AttendeeFormRequest {
    version: string;
    attendeeDetails: AttendeeDetailsMode;
    questions: {
        id: string | null;
        label: string;
        helpText: string | null;
        type: QuestionType;
        isRequired: boolean;
        options: string[];
        minValue: number | null;
        maxValue: number | null;
    }[];
}
