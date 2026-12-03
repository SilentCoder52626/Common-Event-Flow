import type { AuditQuery } from '../types';
import { nextDay, startOfLocalDay } from './format';

/** The audit log's filters as they sit in the address: whole days in the viewer's zone. */
export interface AuditFilters {
    action?: string;
    entityType?: string;
    entityId?: string;
    actorUserId?: string;
    /** yyyy-MM-dd, inclusive. */
    from?: string;
    /** yyyy-MM-dd, inclusive. */
    to?: string;
}

/** What gets recorded, in plain words. */
export const entityTypes: { value: string; label: string }[] = [
    { value: 'Event', label: 'Events' },
    { value: 'User', label: 'Accounts' },
    { value: 'Booking', label: 'Bookings' },
    { value: 'Payment', label: 'Payments' },
    { value: 'TicketType', label: 'Ticket types' },
    { value: 'EventSlot', label: 'Sessions' },
    { value: 'IssuedTicket', label: 'Issued tickets' },
    { value: 'AttendeeForm', label: 'Attendee questions' },
    { value: 'EventCategory', label: 'Categories' },
    { value: 'PlatformSettings', label: 'Platform settings' },
];

export const entityLabel = (type: string): string =>
    entityTypes.find((t) => t.value === type)?.label.replace(/s$/, '') ?? type;

/** The day range becomes instants: from the start of `from` to the start of the day after `to`. */
export const toAuditQuery = (f: AuditFilters): AuditQuery => ({
    ...(f.action ? { action: f.action } : {}),
    ...(f.entityType ? { entityType: f.entityType } : {}),
    ...(f.entityId ? { entityId: f.entityId } : {}),
    ...(f.actorUserId ? { actorUserId: f.actorUserId } : {}),
    ...(f.from ? { from: startOfLocalDay(f.from) } : {}),
    ...(f.to ? { to: startOfLocalDay(nextDay(f.to)) } : {}),
});
