import { draftEvent } from '../testing/fixtures';
import { imageProblem } from './mediaRules';
import {
    describePolicy,
    policyFormSchema,
    policyFromEvent,
    toPolicyRequest,
    type PolicyFormValues,
} from './policyForm';

const values = (overrides: Partial<PolicyFormValues> = {}): PolicyFormValues => ({
    ...policyFromEvent(draftEvent().policy),
    ...overrides,
});

describe('policy wording', () => {
    // The same cases as the backend's EventPolicyTests, so the live preview matches what the server stores.
    it.each([
        ['48', '100', 'Free cancellation until 2 days before the event starts (full refund).'],
        ['36', '100', 'Free cancellation until 36 hours before the event starts (full refund).'],
        ['1', '100', 'Free cancellation until 1 hour before the event starts (full refund).'],
        ['0', '100', 'Free cancellation until the event starts (full refund).'],
        [
            '168',
            '50',
            'Cancellation allowed until 7 days before the event starts, with a 50% refund.',
        ],
        [
            '24',
            '0',
            'Cancellation allowed until 24 hours before the event starts, without a refund.',
        ],
    ])('%s hours, %s%% refund', (hours, refund, expected) => {
        expect(
            describePolicy(values({ cancellationDeadlineHours: hours, refundPercent: refund })),
        ).toBe(expected);
    });

    it('covers events where attendees cannot cancel', () => {
        expect(describePolicy(values({ attendeeCancellationAllowed: false }))).toBe(
            'Bookings cannot be cancelled by attendees.',
        );
    });
});

describe('policy form', () => {
    it('defaults to the cautious platform policy', () => {
        expect(policyFromEvent(null)).toMatchObject({
            cancellationDeadlineHours: '24',
            refundPercent: '0',
            attendeeCancellationAllowed: true,
        });
    });

    it('checks the deadline and refund only when attendees may cancel', () => {
        const bad = values({ cancellationDeadlineHours: '9000', refundPercent: '101' });
        expect(policyFormSchema.safeParse(bad).success).toBe(false);
        expect(
            policyFormSchema.safeParse({ ...bad, attendeeCancellationAllowed: false }).success,
        ).toBe(true);
    });

    it('sends the version and clears settings that do not apply', () => {
        expect(
            toPolicyRequest(values({ attendeeCancellationAllowed: false, refundPercent: '50' }), 3),
        ).toEqual({
            version: 3,
            attendeeCancellationAllowed: false,
            cancellationDeadlineHours: null,
            refundPercent: 0,
            organizerMayCancelBookings: true,
            releaseInventoryOnCancellation: true,
            terms: null,
        });
    });
});

describe('image check before upload', () => {
    const file = (type: string, bytes = 1000): File => {
        const f = new File(['x'], 'photo', { type });
        Object.defineProperty(f, 'size', { value: bytes });
        return f;
    };

    it('accepts JPEG, PNG and WebP up to 5 MB', () => {
        expect(imageProblem(file('image/jpeg'))).toBeNull();
        expect(imageProblem(file('image/webp', 5 * 1024 * 1024))).toBeNull();
    });

    it('explains other types and sizes', () => {
        expect(imageProblem(file('image/gif'))).toBe('Choose a JPEG, PNG or WebP image.');
        expect(imageProblem(file('image/png', 6 * 1024 * 1024))).toBe(
            'This image is 6.0 MB; the limit is 5 MB.',
        );
    });
});
