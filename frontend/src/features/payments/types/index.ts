import type { BookingStatus } from '~features/bookings/types';

/** Where a payment is (server PaymentStatus). */
export type PaymentStatus =
    | 'Initiated'
    | 'Pending'
    | 'Succeeded'
    | 'Failed'
    | 'Cancelled'
    | 'VerificationFailed'
    | 'RefundPending'
    | 'PartiallyRefunded'
    | 'Refunded'
    | 'ReconciliationRequired';

export type RefundStatus = 'Pending' | 'Processing' | 'Succeeded' | 'Failed';

/** GET /payments/methods. */
export interface PaymentMethod {
    code: string;
    name: string;
    /** Test money only; never offered in production. */
    isSimulated: boolean;
}

/** Where to send the payer: open the URL (GET) or post the fields to it (eSewa). */
export interface PaymentRedirect {
    url: string;
    method: 'GET' | 'POST';
    fields: Record<string, string>;
}

/** POST /bookings/{id}/payments, GET /payments/{id}, POST /payments/{id}/verify. */
export interface Payment {
    id: string;
    bookingId: string;
    bookingNumber: string;
    bookingStatus: BookingStatus;
    provider: string;
    isSimulated: boolean;
    reference: string;
    status: PaymentStatus;
    amount: number;
    currencyCode: string;
    failureMessage: string | null;
    createdAtUtc: string;
    verifiedAtUtc: string | null;
    /** Set while the payment is open: where the payer continues. */
    redirect: PaymentRedirect | null;
}

export type SimulatedChoice = 'Pay' | 'Fail' | 'Cancel';

/** GET /payments/simulated/{reference}: the test gateway's own record. */
export interface SimulatedSession {
    reference: string;
    bookingNumber: string;
    amount: number;
    currencyCode: string;
    /** Pending until a choice is made; then Paid, Failed or Cancelled. */
    status: 'Pending' | 'Paid' | 'Failed' | 'Cancelled';
    returnUrl: string;
    cancelUrl: string;
}

export interface CompleteSimulatedRequest {
    choice: SimulatedChoice;
    /** Report a different amount than was due (tests the platform's mismatch handling). */
    paidAmount?: number;
    /** Notify the platform at once, as real gateways do. */
    sendCallback: boolean;
}
