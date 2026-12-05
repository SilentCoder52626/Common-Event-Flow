import AxeBuilder from '@axe-core/playwright';
import type { Page } from '@playwright/test';
import {
    account,
    freeBooking,
    heldBooking,
    hide,
    organizerIdOf,
    publishedEvent,
    existingAccount,
    ticketsOf,
    type Account,
    type PublishedEvent,
} from './support/api';
import { expect, signIn, test } from './support/fixtures';

/**
 * Accessibility and responsive review (Phase 10.4): every main page, as each kind of user sees it,
 * checked by axe-core against WCAG 2.1 A and AA, and for sideways scrolling, at desktop and phone
 * widths and in dark mode. Problems from all pages are reported together.
 */
const wcag = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'];

interface World {
    organizer: Account;
    attendee: Account;
    evt: PublishedEvent;
    bookingId: string;
    ticketCode: string;
    organizerId: string;
}

let world: World;

test.beforeAll(async () => {
    const organizer = await account('organizer');
    const evt = await publishedEvent(organizer, { price: 0 });
    const attendee = await account('attendee');
    const booking = await freeBooking(attendee, evt);
    const [ticket] = await ticketsOf(attendee, booking.id);
    // Every status colour on screen: a booking awaiting payment, and a hidden event.
    const paid = await publishedEvent(organizer, { price: 500 });
    await heldBooking(attendee, paid);
    const admin = await existingAccount(
        process.env.E2E_SUPERADMIN_EMAIL ?? '',
        process.env.E2E_SUPERADMIN_PASSWORD ?? '',
    );
    await hide(admin, await publishedEvent(organizer));
    world = {
        organizer,
        attendee,
        evt,
        bookingId: booking.id,
        ticketCode: ticket?.code ?? '',
        organizerId: await organizerIdOf(evt),
    };
});

type Who = 'visitor' | 'attendee' | 'organizer' | 'admin';

/** Pages to check, by who sees them; `open` puts the page in a state worth checking (e.g. a dialog). */
const pages = (
    w: World,
): { who: Who; path: string; name: string; open?: (page: Page) => Promise<void> }[] => [
    { who: 'visitor', path: '/', name: 'home' },
    { who: 'visitor', path: '/events', name: 'search' },
    { who: 'visitor', path: `/events/${w.evt.slug}`, name: 'event page' },
    { who: 'visitor', path: `/organizers/${w.organizerId}`, name: 'organizer page' },
    { who: 'visitor', path: '/login', name: 'sign in' },
    { who: 'visitor', path: '/register', name: 'sign up' },
    { who: 'visitor', path: '/forgot-password', name: 'forgot password' },
    { who: 'attendee', path: '/bookings', name: 'my bookings' },
    { who: 'attendee', path: `/bookings/${w.bookingId}`, name: 'booking' },
    {
        who: 'attendee',
        path: `/bookings/${w.bookingId}`,
        name: 'cancel booking dialog',
        open: async (page) => {
            await page.getByRole('button', { name: 'Cancel booking' }).click();
            await expect(page.getByRole('dialog')).toBeVisible();
        },
    },
    { who: 'attendee', path: '/tickets', name: 'my tickets' },
    { who: 'attendee', path: `/tickets/${w.ticketCode}`, name: 'ticket' },
    { who: 'attendee', path: '/notifications', name: 'notifications' },
    { who: 'attendee', path: '/account', name: 'account' },
    { who: 'organizer', path: '/organizer/events', name: 'my events' },
    { who: 'organizer', path: '/organizer/events/new', name: 'new event form' },
    { who: 'organizer', path: `/organizer/events/${w.evt.id}`, name: 'event workspace' },
    {
        who: 'organizer',
        path: `/organizer/events/${w.evt.id}`,
        name: 'add ticket type dialog',
        open: async (page) => {
            await page.getByRole('tab', { name: 'Tickets' }).click();
            await page.getByRole('button', { name: 'Add ticket type' }).click();
            await expect(page.getByRole('dialog')).toBeVisible();
        },
    },
    { who: 'organizer', path: `/organizer/events/${w.evt.id}/report`, name: 'event report' },
    {
        who: 'organizer',
        path: `/organizer/events/${w.evt.id}/report?view=attendees`,
        name: 'attendee list',
    },
    { who: 'organizer', path: `/organizer/events/${w.evt.id}/check-in`, name: 'check-in' },
    { who: 'admin', path: '/admin/attention', name: 'admin: attention' },
    { who: 'admin', path: '/admin/users', name: 'admin: accounts' },
    { who: 'admin', path: '/admin/events', name: 'admin: events' },
    { who: 'admin', path: '/admin/bookings', name: 'admin: bookings' },
    { who: 'admin', path: `/admin/bookings/${w.bookingId}`, name: 'admin: booking' },
    { who: 'admin', path: '/admin/payments', name: 'admin: payments' },
    { who: 'admin', path: '/admin/audit-log', name: 'admin: audit log' },
    { who: 'admin', path: '/admin/settings', name: 'admin: settings' },
    { who: 'admin', path: '/admin/categories', name: 'admin: categories' },
];

async function signInAs(page: Page, who: Who): Promise<void> {
    if (who === 'visitor') return;
    if (who === 'admin') {
        await signIn(
            page,
            process.env.E2E_SUPERADMIN_EMAIL ?? '',
            process.env.E2E_SUPERADMIN_PASSWORD,
        );
        return;
    }
    await signIn(page, (who === 'attendee' ? world.attendee : world.organizer).email);
}

/** Checks every page and returns one line per problem. */
async function review(page: Page): Promise<string[]> {
    const problems: string[] = [];
    let signedInAs: Who | null = null;
    for (const p of pages(world)) {
        if (p.who !== signedInAs) {
            await page.context().clearCookies();
            await signInAs(page, p.who);
            signedInAs = p.who;
        }
        await page.goto(p.path);
        await expect(page.getByRole('heading', { level: 1 }).first()).toBeVisible();
        await page.waitForLoadState('networkidle');
        // WCAG 2.4.2: the title names the page (taken from its main heading). Checked before any
        // dialog opens: an open modal rightly hides the page behind it from assistive tech.
        const heading = (
            (await page.getByRole('heading', { level: 1 }).first().textContent()) ?? ''
        )
            .replace(/\s+/g, ' ')
            .trim();
        const title = await page.title();
        if (!title.startsWith(heading)) {
            problems.push(`${p.name}: page title "${title}" does not name the page ("${heading}")`);
        }
        if (p.open) {
            await p.open(page);
            // Check the dialog as people see it, not halfway through its fade-in.
            await page.waitForFunction(() =>
                [...document.querySelectorAll('.MuiDialog-container')].every(
                    (d) => getComputedStyle(d).opacity === '1',
                ),
            );
        }

        const results = await new AxeBuilder({ page }).withTags(wcag).analyze();
        for (const v of results.violations) {
            const where = v.nodes
                .slice(0, 3)
                .map((n) => n.target.join(' '))
                .join(' | ');
            problems.push(
                `${p.name}: [${v.impact}] ${v.id}: ${v.help} (${v.nodes.length}x: ${where})`,
            );
        }
        const overflow = await page.evaluate(
            () => document.documentElement.scrollWidth - window.innerWidth,
        );
        if (overflow > 1) problems.push(`${p.name}: scrolls sideways by ${overflow}px`);
    }
    return problems;
}

test.describe('every main page', () => {
    test.describe.configure({ timeout: 300_000 });

    test('desktop, light', async ({ page }) => {
        await page.setViewportSize({ width: 1280, height: 800 });
        expect(await review(page)).toEqual([]);
    });

    test('phone (320px), light', async ({ page }) => {
        await page.setViewportSize({ width: 320, height: 700 }); // WCAG 1.4.10 reflow width (and 1280px at 400% zoom)
        expect(await review(page)).toEqual([]);
    });

    test('tablet, light', async ({ page }) => {
        await page.setViewportSize({ width: 768, height: 1024 });
        expect(await review(page)).toEqual([]);
    });

    test('desktop, dark', async ({ page }) => {
        await page.emulateMedia({ colorScheme: 'dark' });
        await page.setViewportSize({ width: 1280, height: 800 });
        expect(await review(page)).toEqual([]);
    });
});
