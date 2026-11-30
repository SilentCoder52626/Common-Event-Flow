import type { BookingDetail, BookingSummary, Quote } from '../types';

export const eventId = 'evt-1';
export const generalId = '0b6c1f0a-1d1e-4c51-9a01-0000000000a1';

export const quote = (overrides: Partial<Quote> = {}): Quote => ({
    currencyCode: 'NPR',
    lines: [
        {
            ticketTypeId: generalId,
            eventSlotId: null,
            description: 'General',
            unitPrice: 500,
            quantity: 2,
            lineTotal: 1000,
        },
    ],
    subtotal: 1000,
    discount: null,
    feeAmount: 0,
    taxAmount: 0,
    totalAmount: 1000,
    paymentRequired: true,
    ...overrides,
});

export const bookingDetail = (
    overrides: Partial<BookingDetail['booking']> = {},
    rest: Partial<BookingDetail> = {},
): BookingDetail => ({
    booking: {
        id: 'booking-1',
        bookingNumber: 'EF-7K3M-9QX2',
        eventId,
        status: 'Confirmed',
        paymentRequired: false,
        currencyCode: 'NPR',
        subtotal: 0,
        discountAmount: 0,
        feeAmount: 0,
        taxAmount: 0,
        totalAmount: 0,
        expiresAtUtc: null,
        confirmedAtUtc: '2027-03-01T04:00:00Z',
        createdAtUtc: '2027-03-01T04:00:00Z',
        items: [
            {
                id: 'item-1',
                ticketTypeId: generalId,
                eventSlotId: null,
                description: 'General',
                unitPrice: 0,
                quantity: 2,
                lineTotal: 0,
            },
        ],
        attendees: [
            {
                id: 'a-1',
                bookingItemId: 'item-1',
                fullName: 'Asha Rai',
                email: 'asha@example.com',
                phone: null,
                answers: [{ questionId: 'q', question: 'Diet', value: '["Vegan","Vegetarian"]' }],
            },
            {
                id: 'a-2',
                bookingItemId: 'item-1',
                fullName: 'Asha Rai',
                email: 'asha@example.com',
                phone: null,
                answers: [],
            },
        ],
        ...overrides,
    },
    event: {
        id: eventId,
        slug: 'kathmandu-design-sprint-ab12cd',
        title: 'Kathmandu Design Sprint',
        status: 'Published',
        timeZoneId: 'Asia/Kathmandu',
        startsAt: { utc: '2027-03-20T12:15:00Z', local: '2027-03-20T18:00:00+05:45' },
        endsAt: { utc: '2027-03-20T15:15:00Z', local: '2027-03-20T21:00:00+05:45' },
        mode: 'Hybrid',
        venue: {
            venueName: 'Hotel Annapurna',
            addressLine: 'Durbar Marg',
            city: 'Kathmandu',
            region: null,
            countryCode: 'NP',
            latitude: null,
            longitude: null,
            instructions: null,
        },
        online: {
            platform: 'Zoom',
            joinUrl: 'https://zoom.us/j/555',
            joinInstructions: 'Passcode 4321',
        },
    },
    policy: {
        summary: 'Cancellation allowed until 24 hours before the event starts, without a refund.',
        refundPercent: 0,
        canCancelNow: true,
        cancelUntilUtc: '2027-03-19T12:15:00Z',
    },
    history: [
        {
            from: null,
            to: 'Confirmed',
            by: 'Attendee',
            reason: null,
            atUtc: '2027-03-01T04:00:00Z',
        },
    ],
    cancelledAtUtc: null,
    cancellationReason: null,
    payment: null,
    refunds: [],
    ...rest,
});

export const bookingSummary = (overrides: Partial<BookingSummary> = {}): BookingSummary => ({
    id: 'booking-1',
    bookingNumber: 'EF-7K3M-9QX2',
    status: 'Confirmed',
    eventId,
    eventTitle: 'Kathmandu Design Sprint',
    eventSlug: 'kathmandu-design-sprint-ab12cd',
    timeZoneId: 'Asia/Kathmandu',
    startsAt: { utc: '2027-03-20T12:15:00Z', local: '2027-03-20T18:00:00+05:45' },
    places: 2,
    totalAmount: 0,
    currencyCode: 'NPR',
    expiresAtUtc: null,
    createdAtUtc: '2027-03-01T04:00:00Z',
    ...overrides,
});
