import { account, unique } from './support/api';
import { expect, signIn, test } from './support/fixtures';

/** "2027-03-20T18:00" for datetime-local fields, some days ahead. */
const localIn = (days: number, hour: number): string => {
    const d = new Date(Date.now() + days * 86_400_000);
    return `${d.toISOString().slice(0, 10)}T${String(hour).padStart(2, '0')}:00`;
};

test('an organizer creates an event, adds a location and tickets, publishes it, and visitors can see it', async ({
    page,
}) => {
    const organizer = await account('host');
    const title = `Kathmandu Design Sprint ${unique()}`;

    await signIn(page, organizer.email);
    await page.goto('/organizer/events/new');

    await page.getByLabel(/^Title/).fill(title);
    await page.getByRole('combobox', { name: /category/i }).click();
    await page.getByRole('option', { name: 'Technology' }).click();
    await page.getByRole('combobox', { name: /format/i }).click();
    await page.getByRole('option', { name: 'Workshop' }).click();
    await page.getByLabel(/^Starts/).fill(localIn(5, 18));
    await page.getByLabel(/^Ends/).fill(localIn(5, 21));
    await page.getByLabel(/overall capacity/i).fill('50');
    await page.getByRole('button', { name: 'Save draft' }).click();
    await expect(page.getByRole('heading', { level: 1, name: title })).toBeVisible();

    // A first-time organizer is asked for the profile shown on the public page.
    const needed = page.getByRole('list', { name: 'Still needed before publishing' });
    await needed.getByRole('button', { name: 'Create profile' }).click();
    const profile = page.getByRole('dialog', { name: 'Your organizer profile' });
    await profile.getByLabel(/organizer name/i).fill('Design Circle');
    await profile.getByRole('button', { name: 'Create profile' }).click();
    await expect(profile).toBeHidden();

    await page.getByRole('tab', { name: 'Location' }).click();
    await page.getByLabel(/venue name/i).fill('Patan Hall');
    await page.getByLabel(/^address/i).fill('Mangal Bazaar 1');
    await page.getByLabel(/^city/i).fill('Lalitpur');
    await page.getByLabel(/country code/i).fill('NP');
    await page.getByRole('button', { name: 'Save location' }).click();
    await expect(page.getByText(/saved/i).first()).toBeVisible();

    await page.getByRole('tab', { name: 'Tickets' }).click();
    await page.getByRole('button', { name: 'Add ticket type' }).click();
    const dialog = page.getByRole('dialog', { name: 'Add a ticket type' });
    await dialog.getByLabel(/^Name/).fill('General');
    await dialog.getByLabel(/^Price/).fill('0');
    await dialog.getByLabel(/^Quantity available/).fill('50');
    await dialog.getByRole('button', { name: 'Add ticket' }).click();
    await expect(page.getByText('“General” added.')).toBeVisible();

    await page.getByRole('button', { name: 'Publish' }).click();
    await expect(page.getByText('Published. Your event is now public.')).toBeVisible();

    // A visitor (signed out) finds it.
    await page.context().clearCookies();
    await page.goto(`/events?q=${encodeURIComponent(title)}`);
    await page
        .getByRole('link', { name: new RegExp(title) })
        .first()
        .click();
    await expect(page.getByRole('heading', { level: 1, name: title })).toBeVisible();
    await expect(page.getByText('Patan Hall')).toBeVisible();
});
