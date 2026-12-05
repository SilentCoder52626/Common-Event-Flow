import { account, freeBooking, publishedEvent } from './support/api';
import { expect, signIn, test } from './support/fixtures';

/** What a keyboard-only user needs (WCAG 2.1.1, 2.4.1, 2.4.3, 2.4.7): axe cannot check these. */

test('the first Tab offers a visible skip link that moves focus to the page content', async ({
    page,
}) => {
    // Home, not search: search puts focus in its search box on purpose.
    await page.goto('/');
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible(); // the app has rendered
    await page.keyboard.press('Tab');

    const skip = page.getByRole('link', { name: 'Skip to main content' });
    await expect(skip).toBeFocused();
    await expect(skip).toBeInViewport();
    await page.keyboard.press('Enter');
    await expect(page.locator('#main-content')).toBeFocused();
});

test('the account menu opens from the keyboard and Escape gives focus back', async ({ page }) => {
    const asha = await account('asha');
    await signIn(page, asha.email);

    const button = page.getByRole('button', { name: /Account menu/ });
    await button.focus();
    await page.keyboard.press('Enter');
    await expect(page.getByRole('menuitem').first()).toBeFocused();
    await page.keyboard.press('ArrowDown');
    await expect(page.getByRole('menuitem').nth(1)).toBeFocused();
    await page.keyboard.press('Escape');
    await expect(page.getByRole('menu')).toBeHidden();
    await expect(button).toBeFocused();
});

test('a dialog takes focus, keeps it while open and gives it back when closed', async ({
    page,
}) => {
    const organizer = await account('organizer');
    const evt = await publishedEvent(organizer, { price: 0 });
    const attendee = await account('attendee');
    const booking = await freeBooking(attendee, evt);
    await signIn(page, attendee.email);
    await page.goto(`/bookings/${booking.id}`);

    const trigger = page.getByRole('button', { name: 'Cancel booking' });
    await trigger.focus();
    await page.keyboard.press('Enter');
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible();
    for (let i = 0; i < 8; i++) {
        await page.keyboard.press('Tab');
        expect(
            await dialog.evaluate((d) => d.contains(document.activeElement)),
            'focus stays in the dialog',
        ).toBe(true);
    }
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    await expect(trigger).toBeFocused();
});

test('a place can be booked with the keyboard alone', async ({ page }) => {
    const organizer = await account('organizer');
    const evt = await publishedEvent(organizer, { price: 0 });
    const attendee = await account('attendee');
    await signIn(page, attendee.email);
    await page.goto(`/events/${evt.slug}`);

    await page.getByRole('button', { name: 'One more General' }).focus();
    await page.keyboard.press('Enter');
    await page.keyboard.press('Tab');
    const next = page.getByRole('button', { name: 'Continue' });
    while (!(await next.evaluate((el) => el === document.activeElement))) {
        await page.keyboard.press('Tab');
    }
    await page.keyboard.press('Enter');

    const book = page.getByRole('button', { name: 'Book 1 place' });
    await expect(book).toBeVisible();
    await book.focus();
    await page.keyboard.press('Enter');
    await expect(page.getByText('You are booked.')).toBeVisible();
});
