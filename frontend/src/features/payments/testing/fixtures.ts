import type { Payment, PaymentMethod, SimulatedSession } from '../types';

export const paymentId = '7d0c9a52-3f11-4b8e-9a30-5c1e2f4d6a01';

export const methods = (): PaymentMethod[] => [
    { code: 'esewa', name: 'eSewa', isSimulated: false },
    { code: 'simulated', name: 'Simulated payment (test money)', isSimulated: true },
];

export const payment = (overrides: Partial<Payment> = {}): Payment => ({
    id: paymentId,
    bookingId: 'booking-1',
    bookingNumber: 'EF-7K3M-9QX2',
    bookingStatus: 'PendingPayment',
    provider: 'esewa',
    isSimulated: false,
    reference: 'EFP-7K3M9QX2ABCD',
    status: 'Pending',
    amount: 1000,
    currencyCode: 'NPR',
    failureMessage: null,
    createdAtUtc: '2027-03-01T04:00:00Z',
    verifiedAtUtc: null,
    redirect: null,
    ...overrides,
});

export const simulatedSession = (overrides: Partial<SimulatedSession> = {}): SimulatedSession => ({
    reference: 'EFP-7K3M9QX2ABCD',
    bookingNumber: 'EF-7K3M-9QX2',
    amount: 1000,
    currencyCode: 'NPR',
    status: 'Pending',
    returnUrl: `http://localhost:3000/bookings/booking-1?payment=${paymentId}`,
    cancelUrl: `http://localhost:3000/bookings/booking-1?payment=${paymentId}&cancelled=1`,
    ...overrides,
});
