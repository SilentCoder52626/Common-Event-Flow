import type { TicketStatus } from '~features/tickets/types';

export type CheckInOutcome =
    | 'Admit'
    | 'NotFound'
    | 'WrongEvent'
    | 'EventCancelled'
    | 'TicketVoid'
    | 'Refunded'
    | 'AlreadyCheckedIn'
    | 'TooEarly'
    | 'EventOver';

export type CheckInMethod = 'QrScan' | 'Manual';

export interface CheckIn {
    id: string;
    ticketId: string;
    ticketCode: string;
    attendeeName: string;
    admission: string;
    checkedInAtUtc: string;
    checkedInBy: string;
    method: CheckInMethod;
    status: 'Active' | 'Reversed';
    reversedAtUtc: string | null;
    correctionReason: string | null;
}

/** POST …/check-ins and …/validate: always an answer, admitted or not. */
export interface CheckInResult {
    outcome: CheckInOutcome;
    admitted: boolean;
    message: string;
    /** Only for this event's tickets. */
    ticket: {
        id: string;
        code: string;
        attendeeName: string;
        admission: string;
        bookingNumber: string;
    } | null;
    /** The new check-in (Admit) or the earlier one (AlreadyCheckedIn). */
    checkIn: CheckIn | null;
}

/** GET …/check-ins/search. */
export interface CheckInCandidate {
    ticketId: string;
    code: string;
    attendeeName: string;
    attendeeEmail: string;
    admission: string;
    bookingNumber: string;
    status: TicketStatus;
    checkedInAtUtc: string | null;
}

export interface CheckInSummary {
    validTickets: number;
    checkedIn: number;
}

/** Exactly one: the scanned text, or a code typed in. */
export type CheckInInput = { qr: string; code?: undefined } | { code: string; qr?: undefined };
