import type { Ticket, TicketDetail } from '../types';

/** A 1×1 PNG, standing in for the server's QR image. */
export const qrDataUrl =
    'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAAAAAA6fptVAAAACklEQVR4nGNgAAAAAgABSK+kcQAAAABJRU5ErkJggg==';

export const ticket = (overrides: Partial<Ticket> = {}): Ticket => ({
    id: 'ticket-1',
    code: 'TK-7K3M9-QX2AB',
    attendeeId: 'a-1',
    attendeeName: 'Asha Rai',
    admission: 'General',
    status: 'Valid',
    issuedAtUtc: '2027-03-01T04:00:00Z',
    voidedAtUtc: null,
    ...overrides,
});

export const ticketDetail = (
    overrides: Partial<Ticket> = {},
    rest: Partial<TicketDetail> = {},
): TicketDetail => ({
    ticket: ticket(overrides),
    bookingId: 'booking-1',
    bookingNumber: 'EF-7K3M-9QX2',
    event: {
        id: '0b6c1f0a-1d1e-4c51-9a01-0000000000e1',
        slug: 'kathmandu-design-sprint-ab12cd',
        title: 'Kathmandu Design Sprint',
        status: 'Published',
        timeZoneId: 'Asia/Kathmandu',
        startsAt: { utc: '2027-03-20T12:15:00Z', local: '2027-03-20T18:00:00+05:45' },
        endsAt: { utc: '2027-03-20T15:15:00Z', local: '2027-03-20T21:00:00+05:45' },
        mode: 'Physical',
        venueName: 'Hotel Annapurna',
        addressLine: 'Durbar Marg',
        city: 'Kathmandu',
    },
    qrCode: overrides.status === 'Void' ? null : qrDataUrl,
    ...rest,
});
