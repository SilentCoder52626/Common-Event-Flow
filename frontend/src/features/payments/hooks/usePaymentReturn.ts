import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import type { ApiError } from '@/lib/apiError';
import { bookingKeys } from '~features/bookings/api/bookingsApi';
import { paymentKeys, paymentsApi } from '../api/paymentsApi';
import { isOpen } from '../helpers/payments';
import type { Payment } from '../types';

/** How often, and for how long, the page looks again while the provider has not decided. */
export const pollEveryMs = 3_000;
export const pollWindowMs = 90_000;

export interface PaymentReturnState {
    /** The server's verified view of the payment; undefined until the first answer. */
    payment: Payment | undefined;
    /** Still open and still being checked automatically. */
    waiting: boolean;
    /** Still open, but the automatic checks have stopped (the re-check job carries on). */
    stalled: boolean;
    error: ApiError | null;
    /** Asks the provider again (after a stall). */
    checkAgain: () => void;
    checking: boolean;
}

/**
 * The payer is back from the provider. The redirect itself proves nothing (FR-PAY-06): ask the
 * server to verify with the provider once, then keep reading the payment until it settles or the
 * window ends. The booking is refreshed as soon as the payment changes.
 */
export function usePaymentReturn(
    paymentId: string | undefined,
    bookingId: string,
): PaymentReturnState {
    const queryClient = useQueryClient();
    const [startedAt, setStartedAt] = useState(() => Date.now());
    const enabled = paymentId !== undefined;

    const verified = useQuery({
        queryKey: paymentKeys.verified(paymentId ?? ''),
        queryFn: () => paymentsApi.verify(paymentId ?? ''),
        enabled,
        staleTime: Infinity,
        retry: 1,
    });

    const polled = useQuery({
        queryKey: paymentKeys.detail(paymentId ?? ''),
        queryFn: () => paymentsApi.get(paymentId ?? ''),
        enabled: enabled && verified.data !== undefined && isOpen(verified.data.status),
        initialData: verified.data,
        staleTime: pollEveryMs,
        refetchInterval: (query) => {
            const p = query.state.data;
            return p && isOpen(p.status) && Date.now() - startedAt < pollWindowMs
                ? pollEveryMs
                : false;
        },
    });

    const recheck = useMutation({
        mutationFn: () => paymentsApi.verify(paymentId ?? ''),
        onSuccess: (p) => {
            queryClient.setQueryData(paymentKeys.detail(p.id), p);
            setStartedAt(Date.now()); // look again for a while
        },
    });

    const payment = polled.data ?? verified.data;
    const open = payment !== undefined && isOpen(payment.status);

    // The booking follows the payment: refresh it whenever the payment's status changes.
    const lastStatus = useRef<string | undefined>(undefined);
    useEffect(() => {
        if (!payment) return;
        const status = `${payment.status}/${payment.bookingStatus}`;
        if (status !== lastStatus.current) {
            if (lastStatus.current !== undefined || !isOpen(payment.status)) {
                void queryClient.invalidateQueries({ queryKey: bookingKeys.detail(bookingId) });
                void queryClient.invalidateQueries({ queryKey: bookingKeys.lists });
            }
            lastStatus.current = status;
        }
    }, [payment, bookingId, queryClient]);

    // Note when the window ends, so a still-open payment shows as stalled. A re-check moves the
    // deadline, which makes the recorded one stale again.
    const deadline = startedAt + pollWindowMs;
    const [passedDeadline, setPassedDeadline] = useState<number | null>(null);
    useEffect(() => {
        if (!open) return undefined;
        const timer = setTimeout(
            () => setPassedDeadline(deadline),
            Math.max(0, deadline - Date.now()),
        );
        return () => clearTimeout(timer);
    }, [open, deadline]);
    const windowOver = passedDeadline === deadline;

    return {
        payment,
        waiting: enabled && (payment === undefined ? verified.error === null : open && !windowOver),
        stalled: open && windowOver,
        error: (verified.error ?? recheck.error) as ApiError | null,
        checkAgain: () => recheck.mutate(),
        checking: recheck.isPending,
    };
}
