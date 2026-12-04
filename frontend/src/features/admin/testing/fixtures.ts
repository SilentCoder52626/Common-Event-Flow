import { testUser } from '@/test/renderApp';
import type { AuthUser } from '~features/auth/types';
import type {
    AdminBooking,
    AdminBookingDetail,
    AdminCategory,
    AdminEvent,
    AdminPayment,
    AdminPaymentDetail,
    AdminRefund,
    AdminUser,
    AdminUserDetail,
    AuditEntry,
    Page,
    PaymentExceptions,
    PlatformSettings,
} from '../types';

export const adminUser: AuthUser = { ...testUser, roles: ['Admin'] };

/** Can also change roles. */
export const superAdminUser: AuthUser = { ...testUser, roles: ['SuperAdmin'] };

export const category = (overrides: Partial<AdminCategory> = {}): AdminCategory => ({
    id: 'cat-tech',
    name: 'Technology',
    slug: 'technology',
    description: 'Meetups, talks and hack nights.',
    sortOrder: 10,
    isActive: true,
    createdAtUtc: '2026-11-25T10:00:00Z',
    updatedAtUtc: null,
    ...overrides,
});

export const page = <T>(items: T[], overrides: Partial<Page<T>> = {}): Page<T> => ({
    items,
    page: 1,
    pageSize: 20,
    totalCount: items.length,
    totalPages: 1,
    hasNextPage: false,
    ...overrides,
});

export const kiran: AdminUser = {
    id: '7a1c2c5e-0000-4000-8000-000000000002',
    name: 'Kiran Shrestha',
    email: 'kiran@example.com',
    emailConfirmed: true,
    status: 'Active',
    role: 'User',
    createdAtUtc: '2026-11-02T04:15:00Z',
};

export const userDetail = (overrides: Partial<AdminUserDetail> = {}): AdminUserDetail => ({
    user: kiran,
    eventsOrganized: 2,
    bookings: 3,
    activeSessions: 1,
    lastActiveAtUtc: '2026-12-01T09:00:00Z',
    statusHistory: [],
    ...overrides,
});

export const adminEvent = (overrides: Partial<AdminEvent> = {}): AdminEvent => ({
    id: '9e000000-0000-4000-8000-000000000001',
    title: 'Kathmandu Design Sprint',
    slug: 'kathmandu-design-sprint',
    status: 'Published',
    moderation: 'None',
    moderationReason: null,
    moderatedAtUtc: null,
    startsAt: { utc: '2027-03-20T12:15:00Z', local: '2027-03-20T18:00:00+05:45' },
    organizerUserId: kiran.id,
    organizerName: kiran.name,
    organizerEmail: kiran.email,
    confirmedPlaces: 12,
    createdAtUtc: '2026-11-10T10:00:00Z',
    ...overrides,
});

export const adminBooking = (overrides: Partial<AdminBooking> = {}): AdminBooking => ({
    id: 'b0000000-0000-4000-8000-000000000001',
    number: 'EF-7K2M-9Q4X',
    status: 'Confirmed',
    eventId: adminEvent().id,
    eventTitle: 'Kathmandu Design Sprint',
    userId: testUser.id,
    bookerName: 'Asha Rai',
    bookerEmail: 'asha@example.com',
    places: 2,
    totalAmount: 1000,
    currencyCode: 'NPR',
    createdAtUtc: '2026-12-01T04:00:00Z',
    expiresAtUtc: null,
    ...overrides,
});

export const adminPayment = (overrides: Partial<AdminPayment> = {}): AdminPayment => ({
    id: 'p0000000-0000-4000-8000-000000000001',
    bookingId: adminBooking().id,
    bookingNumber: 'EF-7K2M-9Q4X',
    bookingStatus: 'Confirmed',
    eventTitle: 'Kathmandu Design Sprint',
    payerEmail: 'asha@example.com',
    provider: 'esewa',
    reference: 'PAY-4F7Q2M8K',
    providerTransactionId: '000AB12',
    status: 'Succeeded',
    amount: 1000,
    refundedAmount: 0,
    currencyCode: 'NPR',
    createdAtUtc: '2026-12-01T04:01:00Z',
    verifiedAtUtc: '2026-12-01T04:03:00Z',
    lastCheckedAtUtc: '2026-12-01T04:03:00Z',
    failureCode: null,
    failureMessage: null,
    ...overrides,
});

export const adminRefund = (overrides: Partial<AdminRefund> = {}): AdminRefund => ({
    id: 'r0000000-0000-4000-8000-000000000001',
    paymentId: adminPayment().id,
    bookingId: adminBooking().id,
    amount: 200,
    currencyCode: 'NPR',
    reason: 'Goodwill: the venue changed rooms.',
    requestedBy: 'Administrator',
    status: 'Succeeded',
    providerRefundReference: 'R-1',
    failureMessage: null,
    requestedAtUtc: '2026-12-01T06:00:00Z',
    completedAtUtc: '2026-12-01T06:00:05Z',
    ...overrides,
});

export const bookingDetail = (overrides: Partial<AdminBookingDetail> = {}): AdminBookingDetail => ({
    booking: adminBooking(),
    subtotal: 1000,
    discountAmount: 0,
    feeAmount: 0,
    taxAmount: 0,
    confirmedAtUtc: '2026-12-01T04:03:00Z',
    cancelledAtUtc: null,
    cancellationReason: null,
    cancelledBy: null,
    lines: [
        {
            description: 'General',
            quantity: 2,
            unitPrice: 500,
            lineTotal: 1000,
            currencyCode: 'NPR',
        },
    ],
    attendees: [
        {
            id: 'a1',
            fullName: 'Asha Rai',
            email: 'asha@example.com',
            ticketCode: 'TK-AAAA-1111',
            ticketStatus: 'Valid',
            checkedInAtUtc: null,
        },
        {
            id: 'a2',
            fullName: 'Bikash Thapa',
            email: 'bikash@example.com',
            ticketCode: 'TK-BBBB-2222',
            ticketStatus: 'Valid',
            checkedInAtUtc: '2027-03-20T12:30:00Z',
        },
    ],
    history: [
        {
            from: null,
            to: 'PendingPayment',
            actor: 'Attendee',
            changedByUserId: testUser.id,
            reason: null,
            atUtc: '2026-12-01T04:00:00Z',
        },
        {
            from: 'PendingPayment',
            to: 'Confirmed',
            actor: 'System',
            changedByUserId: null,
            reason: null,
            atUtc: '2026-12-01T04:03:00Z',
        },
    ],
    payments: [adminPayment()],
    refunds: [],
    ...overrides,
});

export const paymentDetail = (overrides: Partial<AdminPaymentDetail> = {}): AdminPaymentDetail => ({
    payment: adminPayment(),
    attempts: [
        {
            number: 1,
            status: 'Succeeded',
            requestReference: 'PAY-4F7Q2M8K',
            providerResponseReference: '000AB12',
            createdAtUtc: '2026-12-01T04:01:00Z',
        },
    ],
    callbacks: [],
    refunds: [],
    ...overrides,
});

export const noExceptions: PaymentExceptions = {
    needsDecision: [],
    unsettled: [],
    failedRefunds: [],
    slowRefunds: [],
    checkedAtUtc: '2026-12-02T08:00:00Z',
};

export const auditEntry = (overrides: Partial<AuditEntry> = {}): AuditEntry => ({
    id: 'au000000-0000-4000-8000-000000000001',
    atUtc: '2026-12-01T06:00:00Z',
    action: 'event.moderated',
    entityType: 'Event',
    entityId: adminEvent().id,
    actorUserId: adminUser.id,
    actorName: 'Mira Admin',
    actorEmail: 'mira@example.com',
    correlationId: 'c-1',
    before: { moderation: 'None' },
    after: { moderation: 'Hidden', reason: 'Reported as spam twice.' },
    ...overrides,
});

export const settings = (overrides: Partial<PlatformSettings> = {}): PlatformSettings => ({
    reservationMinutes: { value: 15, configured: 15, override: null, min: 1, max: 120 },
    maxPlacesPerUserPerEvent: { value: 100, configured: 100, override: null, min: 1, max: 1000 },
    providers: [
        { code: 'esewa', name: 'eSewa', isSimulated: false, paused: false },
        {
            code: 'simulated',
            name: 'Simulated payment (test money)',
            isSimulated: true,
            paused: false,
        },
    ],
    platformFeePercent: 2.5,
    platformFixedFee: { NPR: 10 },
    taxPercent: 13,
    currencies: ['NPR'],
    updatedAtUtc: null,
    updatedByName: null,
    ...overrides,
});
