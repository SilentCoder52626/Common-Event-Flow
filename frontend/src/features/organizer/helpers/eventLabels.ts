import type { ChipProps } from '@mui/material';
import type {
    BookingModel,
    EventFormat,
    EventMode,
    EventStatus,
    SlotCapacityPolicy,
} from '../types';

export const statusLabels: Record<EventStatus, string> = {
    Draft: 'Draft',
    Published: 'Published',
    Unpublished: 'Unpublished',
    Cancelled: 'Cancelled',
    Completed: 'Completed',
};

export const statusColors: Record<EventStatus, ChipProps['color']> = {
    Draft: 'default',
    Published: 'success',
    Unpublished: 'warning',
    Cancelled: 'error',
    Completed: 'info',
};

export const formatLabels: Record<EventFormat, string> = {
    Conference: 'Conference',
    Workshop: 'Workshop',
    Seminar: 'Seminar',
    Webinar: 'Webinar',
    Training: 'Training',
    Appointment: 'Appointment',
    Community: 'Community meetup',
    Other: 'Other',
};

export const modeLabels: Record<EventMode, string> = {
    Physical: 'In person',
    Online: 'Online',
    Hybrid: 'In person and online',
};

export const bookingModelOptions: { value: BookingModel; label: string; hint: string }[] = [
    {
        value: 'TicketsOnly',
        label: 'Tickets',
        hint: 'Attendees choose a ticket type, e.g. Early Bird or VIP.',
    },
    {
        value: 'SlotsOnly',
        label: 'Time slots',
        hint: 'Attendees choose a session or appointment time; each slot has its own price.',
    },
    {
        value: 'TicketsAndSlots',
        label: 'Tickets and time slots',
        hint: 'Attendees choose a ticket and a session, e.g. a conference pass plus a workshop.',
    },
];

export const slotPolicyOptions: { value: SlotCapacityPolicy; label: string; hint: string }[] = [
    {
        value: 'SharedEventCapacity',
        label: 'Slots share the event’s places',
        hint: 'The slots divide the event’s overall capacity between them.',
    },
    {
        value: 'IndependentSessions',
        label: 'Each slot has its own places',
        hint: 'Separate sessions, e.g. the same workshop run twice.',
    },
];
