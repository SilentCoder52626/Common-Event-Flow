import type { CheckInOutcome } from '../types';

/** The headline the door reads at a glance. */
export const outcomeHeadlines: Record<CheckInOutcome, string> = {
    Admit: 'Checked in',
    AlreadyCheckedIn: 'Already checked in',
    NotFound: 'Not a ticket',
    WrongEvent: 'Wrong event',
    EventCancelled: 'Event cancelled',
    TicketVoid: 'Ticket cancelled',
    Refunded: 'Ticket refunded',
    TooEarly: 'Too early',
    EventOver: 'Check-in closed',
};

export type Tone = 'success' | 'warning' | 'error';

export const outcomeTone = (outcome: CheckInOutcome): Tone =>
    outcome === 'Admit' ? 'success' : outcome === 'AlreadyCheckedIn' ? 'warning' : 'error';

/** "18:05" in the event's own time zone. */
export const timeAt = (utc: string, zone: string): string => {
    try {
        return new Intl.DateTimeFormat(undefined, {
            hour: '2-digit',
            minute: '2-digit',
            timeZone: zone,
        }).format(new Date(utc));
    } catch {
        return new Intl.DateTimeFormat(undefined, { hour: '2-digit', minute: '2-digit' }).format(
            new Date(utc),
        );
    }
};
