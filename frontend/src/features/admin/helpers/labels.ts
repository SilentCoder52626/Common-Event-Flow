import type { ChipProps } from '@mui/material';
import type { BookingStatus } from '~features/bookings/types';
import type { EventModeration, EventStatus } from '~features/organizer/types';
import type { PaymentStatus, RefundStatus } from '~features/payments/types';
import type { BookingActor, ModerationAction, PlatformRole, UserStatus } from '../types';

/** A status as staff read it: a word, and a colour that only repeats what the word says. */
export interface StatusLook {
    label: string;
    color: ChipProps['color'];
}

export const userStatusLooks: Record<UserStatus, StatusLook> = {
    Active: { label: 'Active', color: 'success' },
    Suspended: { label: 'Suspended', color: 'error' },
    Deactivated: { label: 'Deactivated', color: 'default' },
};
export const userStatuses = Object.keys(userStatusLooks) as UserStatus[];

export const roleLooks: Record<PlatformRole, StatusLook> = {
    User: { label: 'Regular user', color: 'default' },
    Admin: { label: 'Administrator', color: 'primary' },
    SuperAdmin: { label: 'Super administrator', color: 'secondary' },
};
export const platformRoles = Object.keys(roleLooks) as PlatformRole[];

export const eventStatusLooks: Record<EventStatus, StatusLook> = {
    Draft: { label: 'Draft', color: 'default' },
    Published: { label: 'Published', color: 'success' },
    Unpublished: { label: 'Unpublished', color: 'default' },
    Cancelled: { label: 'Cancelled', color: 'default' },
    Completed: { label: 'Completed', color: 'info' },
};
export const eventStatuses = Object.keys(eventStatusLooks) as EventStatus[];

export const moderationLooks: Record<EventModeration, StatusLook> = {
    None: { label: 'Not moderated', color: 'default' },
    Hidden: { label: 'Hidden from search', color: 'warning' },
    Suspended: { label: 'Suspended', color: 'error' },
};
export const moderations = Object.keys(moderationLooks) as EventModeration[];

export const bookingStatusLooks: Record<BookingStatus, StatusLook> = {
    PendingPayment: { label: 'Awaiting payment', color: 'warning' },
    PaymentReview: { label: 'Payment under review', color: 'info' },
    Confirmed: { label: 'Confirmed', color: 'success' },
    Cancelled: { label: 'Cancelled', color: 'default' },
    Expired: { label: 'Expired', color: 'default' },
};
export const bookingStatuses = Object.keys(bookingStatusLooks) as BookingStatus[];

export const paymentStatusLooks: Record<PaymentStatus, StatusLook> = {
    Initiated: { label: 'Started', color: 'default' },
    Pending: { label: 'Waiting on provider', color: 'warning' },
    VerificationFailed: { label: 'Not verifiable', color: 'warning' },
    Succeeded: { label: 'Paid', color: 'success' },
    Failed: { label: 'Failed', color: 'default' },
    Cancelled: { label: 'Abandoned', color: 'default' },
    RefundPending: { label: 'Refund in progress', color: 'info' },
    PartiallyRefunded: { label: 'Partly refunded', color: 'info' },
    Refunded: { label: 'Refunded', color: 'default' },
    ReconciliationRequired: { label: 'Needs a decision', color: 'error' },
};
export const paymentStatuses = Object.keys(paymentStatusLooks) as PaymentStatus[];

export const refundStatusLooks: Record<RefundStatus, StatusLook> = {
    Pending: { label: 'Requested', color: 'info' },
    Processing: { label: 'In progress', color: 'info' },
    Succeeded: { label: 'Refunded', color: 'success' },
    Failed: { label: 'Failed', color: 'error' },
};

export const actorLabels: Record<BookingActor, string> = {
    Attendee: 'the booker',
    Organizer: 'the organizer',
    Administrator: 'an administrator',
    System: 'the system',
};

/** Audit actions in plain words; unknown ones show as recorded. */
const actionLabels: Record<string, string> = {
    'event.created': 'Event created',
    'event.details_updated': 'Event details edited',
    'event.location_updated': 'Event location edited',
    'event.status_changed': 'Event status changed',
    'event.policy_changed': 'Event policy changed',
    'event.attendee_form_changed': 'Attendee questions changed',
    'event.featured': 'Event featured',
    'event.unfeatured': 'Event no longer featured',
    'event.attendees_exported': 'Attendee list downloaded',
    'event.moderated': 'Event moderated',
    'booking.cancelled_by_organizer': 'Booking cancelled by organizer',
    'payment.refund_requested': 'Refund requested',
    'ticket.checked_in_manually': 'Ticket checked in by hand',
    'ticket.check_in_reversed': 'Check-in reversed',
    'ticket.created': 'Ticket type added',
    'ticket.updated': 'Ticket type edited',
    'ticket.deleted': 'Ticket type deleted',
    'slot.created': 'Session added',
    'slot.updated': 'Session edited',
    'slot.cancelled': 'Session cancelled',
    'slot.deleted': 'Session deleted',
    'category.created': 'Category added',
    'category.updated': 'Category edited',
    'user.suspended': 'Account suspended',
    'user.reinstated': 'Account reinstated',
    'user.role_changed': 'Role changed',
    'platform.settings_changed': 'Platform settings changed',
    'role.granted': 'Role granted',
    'role.revoked': 'Role removed',
};

export const actionLabel = (action: string): string => actionLabels[action] ?? action;

/** What each moderation does, for the menu and the confirmation. */
export const moderationActions: Record<
    ModerationAction,
    { label: string; done: string; consequence: string; destructive: boolean }
> = {
    Hide: {
        label: 'Hide from search',
        done: 'hidden from search',
        consequence:
            'It leaves search and listings. People with the link can still see and book it.',
        destructive: false,
    },
    Suspend: {
        label: 'Suspend',
        done: 'suspended',
        consequence:
            'It comes off the public site and stops taking bookings. Tickets already issued stay valid, and the organizer cannot republish it.',
        destructive: true,
    },
    Restore: {
        label: 'Lift moderation',
        done: 'restored',
        consequence: 'It returns to search and, if published, takes bookings again.',
        destructive: false,
    },
    Remove: {
        label: 'Remove event',
        done: 'removed',
        consequence:
            'The event is cancelled for good. Every paid booking is refunded in full and every ticket holder is told. This cannot be undone.',
        destructive: true,
    },
};

/** The moderations that make sense for an event as it stands; the server checks again. */
export const moderationChoices = (
    status: EventStatus,
    moderation: EventModeration,
): ModerationAction[] => {
    if (status !== 'Published' && status !== 'Unpublished') return [];
    const choices: ModerationAction[] = [];
    if (moderation === 'None') choices.push('Hide');
    if (moderation !== 'Suspended') choices.push('Suspend');
    if (moderation !== 'None') choices.push('Restore');
    choices.push('Remove');
    return choices;
};
