import type { BookingStatus } from '~features/bookings/types';
import type { PaymentStatus } from '~features/payments/types';
import type { EventInstant, EventStatus, Page } from '~features/organizer/types';
import type { TicketStatus } from '~features/tickets/types';

/** GET /organizer/events/{id}/reports/summary. */
export interface EventSummary {
    eventId: string;
    title: string;
    status: EventStatus;
    timeZoneId: string;
    bookings: {
        total: number;
        confirmed: number;
        pendingPayment: number;
        paymentReview: number;
        cancelled: number;
        expired: number;
    };
    /** Attendee places, not orders. Capacity and remaining are null without an overall capacity. */
    places: { capacity: number | null; confirmed: number; held: number; remaining: number | null };
    money: MoneySummary[];
    checkIns: { validTickets: number; checkedIn: number; notYetIn: number; attendanceRate: number };
    generatedAtUtc: string;
    /** A filter chose the bookings described; capacity and remaining stay the whole event's. */
    filtered: boolean;
}

/**
 * Which bookings the overview describes (FR-DASH-07). Dates are days booked (yyyy-MM-dd) in the
 * event's time zone, both ends included; ticket and session pick bookings that include them.
 */
export interface ReportFilter {
    from?: string;
    to?: string;
    ticketTypeId?: string;
    slotId?: string;
    bookingStatus?: BookingStatus;
    paymentStatus?: PaymentStatus;
}

export interface MoneySummary {
    currencyCode: string;
    bookingValue: number;
    paymentsReceived: number;
    paymentCount: number;
    refunded: number;
    refundsInProgress: number;
    fees: number;
    net: number;
}

export interface InventorySales {
    name: string;
    confirmed: number;
    held: number;
    remaining: number;
    salesValue: number;
    bookings: number;
}

export interface TicketSales extends InventorySales {
    ticketTypeId: string;
    price: number;
    currencyCode: string;
    status: string;
    allocated: number;
}

export interface SlotSales extends InventorySales {
    slotId: string;
    startsAt: EventInstant;
    endsAt: EventInstant;
    status: string;
    capacity: number;
}

export interface DailySales {
    /** A calendar day (YYYY-MM-DD) in the event's time zone. */
    date: string;
    currencyCode: string;
    bookings: number;
    places: number;
    value: number;
}

/** GET /organizer/events/{id}/reports/sales. */
export interface EventSales {
    eventId: string;
    timeZoneId: string;
    tickets: TicketSales[];
    slots: SlotSales[];
    daily: DailySales[];
}

export type AttendeeScope = 'Confirmed' | 'Active' | 'Cancelled' | 'All';

export interface AttendeeQuery {
    search?: string;
    scope?: AttendeeScope;
    checkedIn?: boolean;
}

export interface AttendeeRow {
    attendeeId: string;
    name: string;
    email: string;
    phone: string | null;
    admission: string;
    ticketCode: string | null;
    ticketStatus: TicketStatus | null;
    checkedInAtUtc: string | null;
    bookingId: string;
    bookingNumber: string;
    bookingStatus: BookingStatus;
    bookedByName: string;
    bookedByEmail: string;
    bookedAtUtc: string;
    answers: { questionId: string; question: string; answer: string }[];
}

/** GET /organizer/events/{id}/reports/attendees. */
export interface AttendeeList {
    attendees: Page<AttendeeRow>;
    timeZoneId: string;
}
