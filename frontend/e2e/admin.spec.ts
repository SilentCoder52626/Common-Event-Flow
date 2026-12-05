import { account, publishedEvent } from './support/api';
import { expect, signIn, test } from './support/fixtures';

test('the super administrator hides a reported event and it leaves public search', async ({
    page,
}) => {
    const organizer = await account('organizer');
    const evt = await publishedEvent(organizer);
    const email = process.env.E2E_SUPERADMIN_EMAIL;
    const secret = process.env.E2E_SUPERADMIN_PASSWORD;
    test.skip(!email || !secret, 'Needs the seeded super administrator (scripts/test-e2e.sh).');

    await signIn(page, email ?? '', secret);
    await page.getByRole('button', { name: /Account menu/ }).click();
    await page.getByRole('menuitem', { name: 'Administration' }).click();
    await expect(
        page.getByRole('heading', { level: 1, name: 'Payments and refunds that need attention' }),
    ).toBeVisible();

    await page
        .getByRole('navigation', { name: 'Administration' })
        .getByRole('link', { name: 'Events' })
        .click();
    await page.getByRole('textbox', { name: /Title, organizer/ }).fill(evt.title);
    await page.getByRole('button', { name: 'Search' }).click();
    await page.getByRole('button', { name: `Moderate ${evt.title}` }).click();
    await page.getByRole('menuitem', { name: 'Hide from search' }).click();
    const dialog = page.getByRole('dialog');
    await dialog
        .getByRole('textbox', { name: 'Reason' })
        .fill('Reported as spam by three attendees.');
    await dialog.getByRole('button', { name: 'Hide from search' }).click();
    await expect(page.getByText(`${evt.title} is hidden from search.`)).toBeVisible();

    await page.goto(`/events?q=${encodeURIComponent(evt.title)}`);
    await expect(page.getByRole('link', { name: new RegExp(evt.title) })).toHaveCount(0);
    // Its own link still works: hidden, not removed.
    await page.goto(`/events/${evt.slug}`);
    await expect(page.getByRole('heading', { level: 1, name: evt.title })).toBeVisible();
});
