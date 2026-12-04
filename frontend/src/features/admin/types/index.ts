import type { BookingStatus } from '~features/bookings/types';
import type { EventInstant, EventModeration, EventStatus, Page } from '~features/organizer/types';
import type { PaymentStatus, RefundStatus } from '~features/payments/types';
import type { TicketStatus } from '~features/tickets/types';

export type { Page };

/** GET /admin/categories: every category, hidden ones included. */
export interface AdminCategory {
    id: string;
    name: string;
    slug: string;
    description: string | null;
    sortOrder: number;
    isActive: boolean;
    createdAtUtc: string;
    updatedAtUtc: string | null;
}

/** POST /admin/categories and PUT /admin/categories/{id}. An empty slug is made from the name. */
export interface CategoryInput {
    name: string;
    slug: string | null;
    description: string | null;
    sortOrder: number;
    isActive: boolean;
}

// ---- Shared ------------------------------------------------------------------------------------

export type UserStatus = 'Active' | 'Suspended' | 'Deactivated';
/** Every account has exactly one. Super administrators are set up by the platform's operators. */
export type PlatformRole = 'User' | 'Admin' | 'SuperAdmin';
/** What a super administrator can give an account here. */
export type AssignableRole = Exclude<PlatformRole, 'SuperAdmin'>;
export type BookingActor = 'Attendee' | 'Organizer' | 'Administrator' | 'System';
export type ModerationAction = 'Hide' | 'Suspend' | 'Restore' | 'Remove';
export type PaymentAttemptStatus = 'Started' | 'Succeeded' | 'Failed';
export type CallbackStatus = 'Received' | 'Processed' | 'Duplicate' | 'Rejected' | 'Failed';

// ---- Users (GET /admin/users, /admin/users/{id}; PATCH …/status) -------------------------------

export interface AdminUser {
    id: string;
    name: string;
    email: string;
    emailConfirmed: boolean;
    status: UserStatus;
    role: PlatformRole;
    createdAtUtc: string;
}

/** An administrator's action on record, newest first. */
export interface AdminAction {
    action: string;
    reason: string | null;
    atUtc: string;
    byUserId: string | null;
    byName: string | null;
    /** For role changes: the role it gave. */
    role: PlatformRole | null;
}

export interface AdminUserDetail {
    user: AdminUser;
    eventsOrganized: number;
    bookings: number;
    activeSessions: number;
    lastActiveAtUtc: string | null;
    statusHistory: AdminAction[];
}

export interface UserQuery {
    search?: string;
    status?: UserStatus;
    role?: PlatformRole;
}

// ---- Events (GET /admin/events; POST …/moderate) -----------------------------------------------

export interface AdminEvent {
    id: string;
    title: string;
    slug: string;
    status: EventStatus;
    moderation: EventModeration;
    moderationReason: string | null;
    moderatedAtUtc: string | null;
    startsAt: EventInstant;
    organizerUserId: string;
    organizerName: string;
    organizerEmail: string;
    confirmedPlaces: number;
    createdAtUtc: string;
}

export interface EventQuery {
    search?: string;
    status?: EventStatus;
    moderation?: EventModeration;
}

// ---- Bookings (GET /admin/bookings, /admin/bookings/{id}) --------------------------------------

export interface AdminBooking {
    id: string;
    number: string;
    status: BookingStatus;
    eventId: string;
    eventTitle: string;
    userId: string;
    bookerName: string;
    bookerEmail: string;
    places: number;
    totalAmount: number;
    currencyCode: string;
    createdAtUtc: string;
    expiresAtUtc: string | null;
}

export interface AdminBookingDetail {
    booking: AdminBooking;
    subtotal: number;
    discountAmount: number;
    feeAmount: number;
    taxAmount: number;
    confirmedAtUtc: string | null;
    cancelledAtUtc: string | null;
    cancellationReason: string | null;
    cancelledBy: BookingActor | null;
    lines: {
        description: string;
        quantity: number;
        unitPrice: number;
        lineTotal: number;
        currencyCode: string;
    }[];
    attendees: {
        id: string;
        fullName: string;
        email: string;
        ticketCode: string | null;
        ticketStatus: TicketStatus | null;
        checkedInAtUtc: string | null;
    }[];
    history: {
        from: BookingStatus | null;
        to: BookingStatus;
        actor: BookingActor;
        changedByUserId: string | null;
        reason: string | null;
        atUtc: string;
    }[];
    payments: AdminPayment[];
    refunds: AdminRefund[];
}

export interface BookingQuery {
    search?: string;
    status?: BookingStatus;
    eventId?: string;
}

// ---- Payments (GET /admin/payments, /admin/payments/{id}, /admin/payments/exceptions) ----------

export interface AdminPayment {
    id: string;
    bookingId: string;
    bookingNumber: string;
    bookingStatus: BookingStatus;
    eventTitle: string;
    payerEmail: string;
    provider: string;
    reference: string;
    providerTransactionId: string | null;
    status: PaymentStatus;
    amount: number;
    refundedAmount: number;
    currencyCode: string;
    createdAtUtc: string;
    verifiedAtUtc: string | null;
    lastCheckedAtUtc: string | null;
    failureCode: string | null;
    failureMessage: string | null;
}

export interface AdminRefund {
    id: string;
    paymentId: string;
    bookingId: string;
    amount: number;
    currencyCode: string;
    reason: string;
    requestedBy: BookingActor;
    status: RefundStatus;
    providerRefundReference: string | null;
    failureMessage: string | null;
    requestedAtUtc: string;
    completedAtUtc: string | null;
}

export interface AdminPaymentDetail {
    payment: AdminPayment;
    attempts: {
        number: number;
        status: PaymentAttemptStatus;
        requestReference: string | null;
        providerResponseReference: string | null;
        createdAtUtc: string;
    }[];
    callbacks: {
        receivedAtUtc: string;
        status: CallbackStatus;
        externalEventId: string | null;
        failureReason: string | null;
    }[];
    refunds: AdminRefund[];
}

export interface PaymentQuery {
    search?: string;
    status?: PaymentStatus;
    provider?: string;
}

/** The refund and reconciliation monitor; each list oldest first, at most 100. */
export interface PaymentExceptions {
    needsDecision: AdminPayment[];
    unsettled: AdminPayment[];
    failedRefunds: AdminRefund[];
    slowRefunds: AdminRefund[];
    checkedAtUtc: string;
}

/** POST /admin/payments/{id}/refunds. No amount: everything not yet refunded. */
export interface RefundInput {
    amount?: number;
    reason: string;
}

// ---- Audit log (GET /admin/audit-logs, /admin/audit-logs/actions) ------------------------------

export interface AuditEntry {
    id: string;
    atUtc: string;
    action: string;
    entityType: string;
    entityId: string;
    actorUserId: string | null;
    actorName: string | null;
    actorEmail: string | null;
    correlationId: string | null;
    before: Record<string, unknown> | null;
    after: Record<string, unknown> | null;
}

export interface AuditQuery {
    action?: string;
    entityType?: string;
    entityId?: string;
    actorUserId?: string;
    /** ISO instants; `to` is exclusive. */
    from?: string;
    to?: string;
}

// ---- Settings (GET/PUT /admin/settings) --------------------------------------------------------

export interface AdjustableSetting {
    /** In force now. */
    value: number;
    configured: number;
    /** The administrators' value; null follows configuration. */
    override: number | null;
    min: number;
    max: number;
}

export interface ProviderSetting {
    code: string;
    name: string;
    isSimulated: boolean;
    paused: boolean;
}

export interface PlatformSettings {
    reservationMinutes: AdjustableSetting;
    maxPlacesPerUserPerEvent: AdjustableSetting;
    providers: ProviderSetting[];
    platformFeePercent: number;
    platformFixedFee: Record<string, number>;
    taxPercent: number;
    currencies: string[];
    updatedAtUtc: string | null;
    updatedByName: string | null;
}

export interface SettingsInput {
    reservationMinutes: number | null;
    maxPlacesPerUserPerEvent: number | null;
    pausedProviders: string[];
    reason: string;
}
