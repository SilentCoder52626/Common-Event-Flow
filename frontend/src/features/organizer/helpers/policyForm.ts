import { z } from 'zod';
import type { EventPolicy, PolicyRequest } from '../types';

export const PolicyLimits = { maxDeadlineHours: 24 * 365, termsMax: 5000 } as const;

export const policyFormSchema = z
    .object({
        attendeeCancellationAllowed: z.boolean(),
        cancellationDeadlineHours: z.string().trim(),
        refundPercent: z.string().trim(),
        organizerMayCancelBookings: z.boolean(),
        releaseInventoryOnCancellation: z.boolean(),
        terms: z
            .string()
            .trim()
            .max(
                PolicyLimits.termsMax,
                `At most ${PolicyLimits.termsMax.toLocaleString()} characters`,
            ),
    })
    .superRefine((v, ctx) => {
        if (!v.attendeeCancellationAllowed) return;
        const h = v.cancellationDeadlineHours;
        if (!/^\d+$/.test(h) || Number(h) > PolicyLimits.maxDeadlineHours) {
            ctx.addIssue({
                code: 'custom',
                path: ['cancellationDeadlineHours'],
                message: `Hours before the start, 0 to ${PolicyLimits.maxDeadlineHours.toLocaleString()}`,
            });
        }
        if (!/^\d+$/.test(v.refundPercent) || Number(v.refundPercent) > 100) {
            ctx.addIssue({
                code: 'custom',
                path: ['refundPercent'],
                message: 'A whole percentage from 0 to 100',
            });
        }
    });

export type PolicyFormValues = z.infer<typeof policyFormSchema>;

export const policyFormFields = [
    'cancellationDeadlineHours',
    'refundPercent',
    'terms',
] as const satisfies readonly (keyof PolicyFormValues)[];

/** The platform default (open decision 8): cancel until 24 h before, no refund. */
export function policyFromEvent(policy: EventPolicy | null): PolicyFormValues {
    return {
        attendeeCancellationAllowed: policy?.attendeeCancellationAllowed ?? true,
        cancellationDeadlineHours: String(policy?.cancellationDeadlineHours ?? 24),
        refundPercent: String(policy?.refundPercent ?? 0),
        organizerMayCancelBookings: policy?.organizerMayCancelBookings ?? true,
        releaseInventoryOnCancellation: policy?.releaseInventoryOnCancellation ?? true,
        terms: policy?.terms ?? '',
    };
}

export function toPolicyRequest(v: PolicyFormValues, version: number): PolicyRequest {
    const allowed = v.attendeeCancellationAllowed;
    return {
        version,
        attendeeCancellationAllowed: allowed,
        cancellationDeadlineHours: allowed ? Number(v.cancellationDeadlineHours) : null,
        refundPercent: allowed ? Number(v.refundPercent) : 0,
        organizerMayCancelBookings: v.organizerMayCancelBookings,
        releaseInventoryOnCancellation: v.releaseInventoryOnCancellation,
        terms: v.terms.trim() === '' ? null : v.terms.trim(),
    };
}

/** The attendee-facing sentence, worded exactly as the server's EventPolicy.Describe(). */
export function describePolicy(v: PolicyFormValues): string {
    if (!v.attendeeCancellationAllowed) return 'Bookings cannot be cancelled by attendees.';
    const h = Number(v.cancellationDeadlineHours);
    const deadline =
        !Number.isInteger(h) || h <= 0
            ? 'until the event starts'
            : h === 1
              ? 'until 1 hour before the event starts'
              : h % 24 === 0 && h >= 48
                ? `until ${h / 24} days before the event starts`
                : `until ${h} hours before the event starts`;
    const refund = Number(v.refundPercent);
    if (refund === 100) return `Free cancellation ${deadline} (full refund).`;
    if (refund === 0 || !Number.isFinite(refund))
        return `Cancellation allowed ${deadline}, without a refund.`;
    return `Cancellation allowed ${deadline}, with a ${refund}% refund.`;
}
