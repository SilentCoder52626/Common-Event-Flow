import type { AttendeeList, AttendeeRow, EventSales, EventSummary } from '../types';

export const eventId = 'event-new';

export const summary = (overrides: Partial<EventSummary> = {}): EventSummary => ({
    eventId,
    title: 'Design Sprint',
    status: 'Published',
    timeZoneId: 'Asia/Kathmandu',
    bookings: {
        total: 5,
        confirmed: 3,
        pendingPayment: 1,
        paymentReview: 0,
        cancelled: 1,
        expired: 0,
    },
    places: { capacity: 120, confirmed: 6, held: 1, remaining: 113 },
    money: [
        {
            currencyCode: 'NPR',
            bookingValue: 1650,
            paymentsReceived: 1650,
            paymentCount: 2,
            refunded: 275,
            refundsInProgress: 50,
            fees: 125,
            net: 1250,
        },
    ],
    checkIns: { validTickets: 6, checkedIn: 1, notYetIn: 5, attendanceRate: 0.1667 },
    generatedAtUtc: '2027-03-20T12:00:00Z',
    filtered: false,
    ...overrides,
});

export const sales = (overrides: Partial<EventSales> = {}): EventSales => ({
    eventId,
    timeZoneId: 'Asia/Kathmandu',
    tickets: [
        {
            ticketTypeId: 't-vip',
            name: 'VIP',
            price: 500,
            currencyCode: 'NPR',
            status: 'Active',
            allocated: 20,
            confirmed: 3,
            held: 1,
            remaining: 16,
            salesValue: 1500,
            bookings: 2,
        },
        {
            ticketTypeId: 't-gen',
            name: 'General',
            price: 0,
            currencyCode: 'NPR',
            status: 'Active',
            allocated: 20,
            confirmed: 3,
            held: 0,
            remaining: 17,
            salesValue: 0,
            bookings: 1,
        },
    ],
    slots: [],
    daily: [
        { date: '2027-03-01', currencyCode: 'NPR', bookings: 1, places: 2, value: 1100 },
        { date: '2027-03-04', currencyCode: 'NPR', bookings: 2, places: 4, value: 550 },
    ],
    ...overrides,
});

export const attendee = (overrides: Partial<AttendeeRow> = {}): AttendeeRow => ({
    attendeeId: 'a-1',
    name: 'Asha Rai',
    email: 'asha@example.com',
    phone: null,
    admission: 'General',
    ticketCode: 'TK-7K3M9-QX2AB',
    ticketStatus: 'Valid',
    checkedInAtUtc: null,
    bookingId: 'b-1',
    bookingNumber: 'EF-7K3M-9QX2',
    bookingStatus: 'Confirmed',
    bookedByName: 'Asha Rai',
    bookedByEmail: 'asha@example.com',
    bookedAtUtc: '2027-03-01T04:00:00Z',
    answers: [],
    ...overrides,
});

export const attendeeList = (items: AttendeeRow[], totalCount = items.length): AttendeeList => ({
    attendees: {
        items,
        page: 1,
        pageSize: 50,
        totalCount,
        totalPages: Math.ceil(totalCount / 50),
        hasNextPage: totalCount > 50,
    },
    timeZoneId: 'Asia/Kathmandu',
});
