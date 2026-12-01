import type { EventInstant, EventMode, EventStatus } from '~features/organizer/types';

export type TicketStatus = 'Valid' | 'Void';

/** A row of GET /bookings/{id}/tickets. */
export interface Ticket {
    id: string;
    /** The public code, e.g. "TK-7K3M9-QX2AB", for looking a ticket up by hand. */
    code: string;
    attendeeId: string;
    attendeeName: string;
    /** What it admits: the ticket type and/or session. */
    admission: string;
    status: TicketStatus;
    issuedAtUtc: string;
    voidedAtUtc: string | null;
}

/** GET /tickets/{code}. */
export interface TicketDetail {
    ticket: Ticket;
    bookingId: string;
    bookingNumber: string;
    event: {
        id: string;
        slug: string;
        title: string;
        status: EventStatus;
        timeZoneId: string;
        startsAt: EventInstant;
        endsAt: EventInstant;
        mode: EventMode;
        venueName: string | null;
        addressLine: string | null;
        city: string | null;
    };
    /** PNG data URL; null once the ticket is void. */
    qrCode: string | null;
}

/** A row of GET /tickets (all my tickets). */
export interface MyTicket {
    ticket: Ticket;
    bookingId: string;
    eventTitle: string;
    eventSlug: string;
    timeZoneId: string;
    startsAt: EventInstant;
    endsAt: EventInstant;
    venueName: string | null;
    city: string | null;
    /** Valid, and the event is neither over nor cancelled. */
    upcoming: boolean;
}
