import type { PaymentStatus, RefundStatus } from '~features/payments/types';
import type {
    EventInstant,
    EventMode,
    EventStatus,
    MeetingPlatform,
    Page,
    Venue,
} from '~features/organizer/types';

export type BookingStatus =
    'PendingPayment' | 'Confirmed' | 'Cancelled' | 'Expired' | 'PaymentReview';
export type BookingActor = 'Attendee' | 'Organizer' | 'Administrator' | 'System';
export type AttendeeDetailsMode = 'BookerOnly' | 'EveryAttendee';
export type QuestionType =
    'ShortText' | 'LongText' | 'Number' | 'SingleChoice' | 'MultipleChoice' | 'Checkbox';

/** What someone picked: a ticket, a slot, or both, and how many places. Never a price. */
export interface SelectedLine {
    ticketTypeId: string | null;
    eventSlotId: string | null;
    quantity: number;
}

/** POST /events/{id}/quote: the server's order summary. */
export interface Quote {
    currencyCode: string;
    lines: {
        ticketTypeId: string | null;
        eventSlotId: string | null;
        description: string;
        unitPrice: number;
        quantity: number;
        lineTotal: number;
    }[];
    subtotal: number;
    discount: { amount: number; description: string } | null;
    feeAmount: number;
    taxAmount: number;
    totalAmount: number;
    paymentRequired: boolean;
}

export interface AttendeeQuestion {
    id: string;
    label: string;
    helpText: string | null;
    type: QuestionType;
    isRequired: boolean;
    options: string[];
    minValue: number | null;
    maxValue: number | null;
}

/** GET /events/{id}/attendee-form. */
export interface PublicAttendeeForm {
    attendeeDetails: AttendeeDetailsMode;
    questions: AttendeeQuestion[];
}

export interface AnswerRequest {
    questionId: string;
    value?: string | number | boolean;
    values?: string[];
}

export interface AttendeeRequest {
    lineIndex: number;
    fullName?: string;
    email?: string;
    phone?: string;
    answers?: AnswerRequest[];
}

export interface CreateBookingRequest {
    eventId: string;
    lines: SelectedLine[];
    attendees: AttendeeRequest[];
}

export interface Booking {
    id: string;
    bookingNumber: string;
    eventId: string;
    status: BookingStatus;
    paymentRequired: boolean;
    currencyCode: string;
    subtotal: number;
    discountAmount: number;
    feeAmount: number;
    taxAmount: number;
    totalAmount: number;
    expiresAtUtc: string | null;
    confirmedAtUtc: string | null;
    createdAtUtc: string;
    items: {
        id: string;
        ticketTypeId: string | null;
        eventSlotId: string | null;
        description: string;
        unitPrice: number;
        quantity: number;
        lineTotal: number;
    }[];
    attendees: {
        id: string;
        bookingItemId: string;
        fullName: string;
        email: string;
        phone: string | null;
        answers: { questionId: string; question: string; value: string }[];
    }[];
}

/** GET /bookings/{id}. */
export interface BookingDetail {
    booking: Booking;
    event: {
        id: string;
        slug: string;
        title: string;
        status: EventStatus;
        timeZoneId: string;
        startsAt: EventInstant;
        endsAt: EventInstant;
        mode: EventMode;
        venue: Venue | null;
        /** Only once the booking is confirmed (and the event is going ahead). */
        online: {
            platform: MeetingPlatform;
            joinUrl: string | null;
            joinInstructions: string | null;
        } | null;
    };
    policy: {
        summary: string;
        refundPercent: number;
        canCancelNow: boolean;
        cancelUntilUtc: string | null;
    };
    history: {
        from: BookingStatus | null;
        to: BookingStatus;
        by: BookingActor;
        reason: string | null;
        atUtc: string;
    }[];
    cancelledAtUtc: string | null;
    cancellationReason: string | null;
    /** The latest payment, once one was started. */
    payment: BookingPayment | null;
    /** Newest first. */
    refunds: BookingRefund[];
}

export interface BookingPayment {
    id: string;
    provider: string;
    status: PaymentStatus;
    amount: number;
    refundedAmount: number;
    currencyCode: string;
    failureMessage: string | null;
    createdAtUtc: string;
}

export interface BookingRefund {
    id: string;
    amount: number;
    currencyCode: string;
    status: RefundStatus;
    requestedAtUtc: string;
    completedAtUtc: string | null;
}

/** A row of GET /bookings. */
export interface BookingSummary {
    id: string;
    bookingNumber: string;
    status: BookingStatus;
    eventId: string;
    eventTitle: string;
    eventSlug: string;
    timeZoneId: string;
    startsAt: EventInstant;
    places: number;
    totalAmount: number;
    currencyCode: string;
    expiresAtUtc: string | null;
    createdAtUtc: string;
}

export type BookingPage = Page<BookingSummary>;
