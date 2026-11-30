import { apiClient } from '@/lib/apiClient';
import type { CompleteSimulatedRequest, Payment, PaymentMethod, SimulatedSession } from '../types';

const ref = (reference: string): string => encodeURIComponent(reference);

export const paymentsApi = {
    async methods(): Promise<PaymentMethod[]> {
        const { data } = await apiClient.get<PaymentMethod[]>('/payments/methods');
        return data;
    },

    /**
     * Starts paying for a booking with a provider. Each click needs its own `idempotencyKey`
     * (a provider like eSewa refuses a repeated transaction); resending the same key returns the
     * attempt already made.
     */
    async start(bookingId: string, provider: string, idempotencyKey: string): Promise<Payment> {
        const { data } = await apiClient.post<Payment>(
            `/bookings/${encodeURIComponent(bookingId)}/payments`,
            { provider },
            { headers: { 'Idempotency-Key': idempotencyKey } },
        );
        return data;
    },

    async get(paymentId: string): Promise<Payment> {
        const { data } = await apiClient.get<Payment>(`/payments/${encodeURIComponent(paymentId)}`);
        return data;
    },

    /** Asks the provider (server to server) what happened. Safe to repeat. */
    async verify(paymentId: string): Promise<Payment> {
        const { data } = await apiClient.post<Payment>(
            `/payments/${encodeURIComponent(paymentId)}/verify`,
            {},
        );
        return data;
    },

    async simulatedSession(reference: string): Promise<SimulatedSession> {
        const { data } = await apiClient.get<SimulatedSession>(
            `/payments/simulated/${ref(reference)}`,
        );
        return data;
    },

    /** Records the payer's choice on the test gateway; returns where to send them back. */
    async completeSimulated(
        reference: string,
        body: CompleteSimulatedRequest,
    ): Promise<{ returnUrl: string }> {
        const { data } = await apiClient.post<{ returnUrl: string }>(
            `/payments/simulated/${ref(reference)}/complete`,
            body,
        );
        return data;
    },
};

export const paymentKeys = {
    all: ['payments'] as const,
    methods: ['payments', 'methods'] as const,
    detail: (paymentId: string) => ['payments', 'detail', paymentId] as const,
    /** The one verification made when the payer comes back. */
    verified: (paymentId: string) => ['payments', 'verified', paymentId] as const,
    simulated: (reference: string) => ['payments', 'simulated', reference] as const,
};
