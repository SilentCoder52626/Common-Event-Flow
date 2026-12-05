import { emailTo, linkIn } from './mailpit';

/**
 * Sets up what a journey needs (accounts, published events, bookings) through the real API, so
 * each test drives only the journey it is about through the browser.
 */
const api = `${process.env.E2E_API_URL}/api/v1`;
export const password = 'Kathmandu2026';
const technology = '0b6c1f0a-1d1e-4c51-9a01-000000000001'; // seeded category

/** A tag unique to this run, so tests never meet another run's data. */
export const unique = (): string =>
    `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;

async function call<T>(method: string, path: string, body?: unknown, token?: string): Promise<T> {
    const response = await fetch(`${api}${path}`, {
        method,
        headers: {
            ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
            ...(token ? { Authorization: `Bearer ${token}` } : {}),
        },
        body: body === undefined ? undefined : JSON.stringify(body),
    });
    if (!response.ok) {
        throw new Error(`${method} ${path} failed: ${response.status} ${await response.text()}`);
    }
    const text = await response.text();
    return (text ? JSON.parse(text) : undefined) as T;
}

export interface Account {
    email: string;
    name: string;
    token: string;
}

/** Registers, verifies the email through the link that was sent, and signs in. */
export async function account(label: string): Promise<Account> {
    const email = `${label}-${unique()}@e2e.test`;
    const name = `${label[0]?.toUpperCase()}${label.slice(1)} Tester`;
    await call('POST', '/auth/register', { name, email, password });
    const mail = await emailTo(email, /confirm|verify/i);
    const url = new URL(
        linkIn(mail.text, `${process.env.E2E_WEB_URL ?? 'http://localhost:4173'}/verify-email`),
    );
    await call('POST', '/auth/verify-email', {
        userId: url.searchParams.get('userId'),
        token: url.searchParams.get('token'),
    });
    const login = await call<{ accessToken: string }>('POST', '/auth/login', { email, password });
    return { email, name, token: login.accessToken };
}

/** Wall-clock time in Kathmandu `hours` from now, on the hour ("2027-03-20T18:00"). */
const kathmanduIn = (hours: number): string => {
    const at = new Date(Date.now() + (5 * 60 + 45) * 60_000 + hours * 3_600_000);
    return `${at.toISOString().slice(0, 13)}:00`;
};

export interface PublishedEvent {
    id: string;
    slug: string;
    title: string;
    ticketId: string;
}

/**
 * A published, in-person event with one ticket type, three hours long, starting in `startsInHours`
 * (check-in opens 24 hours before the start, so a check-in test needs one starting soon).
 */
export async function publishedEvent(
    organizer: Account,
    { price = 0, places = 20, startsInHours = 72 } = {},
): Promise<PublishedEvent> {
    await call(
        'POST',
        '/organizers/me',
        { displayName: `${organizer.name}'s Events` },
        organizer.token,
    ).catch(() => undefined);
    const title = `Smoke Test Meetup ${unique()}`;
    const evt = await call<{ id: string; slug: string }>(
        'POST',
        '/organizer/events',
        {
            title,
            summary: 'Monthly meetup.',
            categoryId: technology,
            format: 'Community',
            mode: 'Physical',
            timeZoneId: 'Asia/Kathmandu',
            startsAtLocal: kathmanduIn(startsInHours + 1),
            endsAtLocal: kathmanduIn(startsInHours + 4),
            capacity: places,
            bookingModel: 'TicketsOnly',
            venue: {
                venueName: 'Hall',
                addressLine: 'Street 1',
                city: 'Kathmandu',
                countryCode: 'NP',
            },
        },
        organizer.token,
    );
    const ticket = await call<{ id: string }>(
        'POST',
        `/organizer/events/${evt.id}/tickets`,
        { name: 'General', price, currencyCode: 'NPR', allocatedQuantity: places },
        organizer.token,
    );
    await call('POST', `/organizer/events/${evt.id}/publish`, {}, organizer.token);
    return { id: evt.id, slug: evt.slug, title, ticketId: ticket.id };
}

/** Signs in with an existing account (e.g. the seeded super administrator). */
export async function existingAccount(email: string, secret: string): Promise<Account> {
    const login = await call<{ accessToken: string; user: { name: string } }>(
        'POST',
        '/auth/login',
        { email, password: secret },
    );
    return { email, name: login.user.name, token: login.accessToken };
}

/** A held booking of one paid place, awaiting payment. */
export async function heldBooking(attendee: Account, evt: PublishedEvent): Promise<string> {
    const booking = await call<{ id: string; status: string }>(
        'POST',
        '/bookings',
        {
            eventId: evt.id,
            idempotencyKey: `e2e-${unique()}`,
            lines: [{ ticketTypeId: evt.ticketId, quantity: 1 }],
        },
        attendee.token,
    );
    if (booking.status !== 'PendingPayment')
        throw new Error(`Expected a held booking, got ${booking.status}.`);
    return booking.id;
}

/** An administrator hides an event from search. */
export async function hide(admin: Account, evt: PublishedEvent): Promise<void> {
    await call(
        'POST',
        `/admin/events/${evt.id}/moderate`,
        { action: 'Hide', reason: 'Hidden for the accessibility review.' },
        admin.token,
    );
}

/** A confirmed free booking of one place. */
export async function freeBooking(
    attendee: Account,
    evt: PublishedEvent,
): Promise<{ id: string; number: string }> {
    const booking = await call<{ id: string; bookingNumber: string; status: string }>(
        'POST',
        '/bookings',
        {
            eventId: evt.id,
            idempotencyKey: `e2e-${unique()}`,
            lines: [{ ticketTypeId: evt.ticketId, quantity: 1 }],
        },
        attendee.token,
    );
    if (booking.status !== 'Confirmed')
        throw new Error(`Expected a confirmed free booking, got ${booking.status}.`);
    return { id: booking.id, number: booking.bookingNumber };
}

/** The tickets of a booking, as its holder sees them. */
export async function ticketsOf(attendee: Account, bookingId: string): Promise<{ code: string }[]> {
    return call<{ code: string }[]>(
        'GET',
        `/bookings/${bookingId}/tickets`,
        undefined,
        attendee.token,
    );
}

/** The organizer's public profile id, from the public event page. */
export async function organizerIdOf(evt: PublishedEvent): Promise<string> {
    const page = await call<{ organizer: { id: string } | null }>('GET', `/events/${evt.slug}`);
    if (!page.organizer) throw new Error('The event has no organizer profile.');
    return page.organizer.id;
}
