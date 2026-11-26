import type { BookingModel, EventInstant, EventStatus } from '~features/organizer/types';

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
