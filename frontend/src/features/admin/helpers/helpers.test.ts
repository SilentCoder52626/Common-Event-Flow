import { toAuditQuery } from './audit';
import {
    changedFields,
    counted,
    formatValue,
    formatWallClock,
    nextDay,
    startOfLocalDay,
} from './format';
import { moderationChoices } from './labels';
import { refundBlocker } from './payments';
import { compact, dayParam, guidParam, oneOf, pageParam, textParam } from './search';
import { adminPayment } from '../testing/fixtures';

describe('admin helpers', () => {
    it('shows an event time as the organizer set it, wherever the viewer is', () => {
        expect(formatWallClock('2027-03-20T18:00:00+05:45')).toMatch(/Mar 20, 2027.*6:00\s?PM/);
        expect(formatWallClock('not a time')).toBe('not a time');
    });

    it('sends a range of whole days as instants, the last day included', () => {
        expect(nextDay('2027-02-28')).toBe('2027-03-01');
        expect(nextDay('2028-02-28')).toBe('2028-02-29');
        expect(
            toAuditQuery({ from: '2027-03-01', to: '2027-03-01', action: 'event.moderated' }),
        ).toEqual({
            action: 'event.moderated',
            from: startOfLocalDay('2027-03-01'),
            to: startOfLocalDay('2027-03-02'),
        });
        expect(new Date(startOfLocalDay('2027-03-01')).getDate()).toBe(1);
        expect(toAuditQuery({})).toEqual({});
    });

    it('lists every field a change touched, with both values', () => {
        expect(changedFields({ a: 1, b: 'x' }, { b: 'y', c: true })).toEqual([
            { field: 'a', before: 1, after: undefined },
            { field: 'b', before: 'x', after: 'y' },
            { field: 'c', before: undefined, after: true },
        ]);
        expect(changedFields(null, null)).toEqual([]);
        expect(formatValue(null)).toBe('—');
        expect(formatValue('')).toBe('—');
        expect(formatValue({ role: 'Admin' })).toBe('{"role":"Admin"}');
        expect(counted('entry', 'entries')(1)).toBe('1 entry');
        expect(counted('entry', 'entries')(1204)).toBe(`${(1204).toLocaleString()} entries`);
    });

    it('offers only the moderations that fit the event as it stands', () => {
        expect(moderationChoices('Published', 'None')).toEqual(['Hide', 'Suspend', 'Remove']);
        expect(moderationChoices('Published', 'Hidden')).toEqual(['Suspend', 'Restore', 'Remove']);
        expect(moderationChoices('Unpublished', 'Suspended')).toEqual(['Restore', 'Remove']);
        expect(moderationChoices('Draft', 'None')).toEqual([]);
        expect(moderationChoices('Cancelled', 'Suspended')).toEqual([]);
    });

    it('says why a payment cannot be refunded', () => {
        expect(refundBlocker(adminPayment())).toBeNull();
        expect(
            refundBlocker(adminPayment({ status: 'PartiallyRefunded', refundedAmount: 200 })),
        ).toBeNull();
        expect(refundBlocker(adminPayment({ status: 'ReconciliationRequired' }))).toBeNull();
        expect(refundBlocker(adminPayment({ status: 'RefundPending' }))).toMatch(/in progress/);
        expect(refundBlocker(adminPayment({ status: 'Refunded', refundedAmount: 1000 }))).toMatch(
            /Everything/,
        );
        expect(refundBlocker(adminPayment({ status: 'Failed' }))).toMatch(/Nothing was received/);
    });

    it('keeps only well-formed values from the address', () => {
        expect(textParam('  EF-7K2M  ')).toBe('EF-7K2M');
        expect(textParam('   ')).toBeUndefined();
        expect(textParam('x'.repeat(150))).toHaveLength(100);
        expect(pageParam('3')).toBe(3);
        expect(pageParam('1')).toBeUndefined();
        expect(pageParam('2.5')).toBeUndefined();
        expect(oneOf('Active', ['Active', 'Suspended'])).toBe('Active');
        expect(oneOf('active', ['Active'])).toBeUndefined();
        expect(guidParam('9E000000-0000-4000-8000-000000000001')).toBe(
            '9e000000-0000-4000-8000-000000000001',
        );
        expect(guidParam('../etc')).toBeUndefined();
        expect(dayParam('2027-02-30')).toBeUndefined();
        expect(dayParam('2027-02-28')).toBe('2027-02-28');
        expect(compact({ a: 1, b: undefined, c: '' })).toEqual({ a: 1 });
    });
});
