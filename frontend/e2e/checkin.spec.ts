import { account, freeBooking, publishedEvent } from './support/api';
import { expect, signIn, test } from './support/fixtures';

test('an organizer finds an attendee at the door and checks them in, once', async ({ page }) => {
    const organizer = await account('organizer');
    const evt = await publishedEvent(organizer, { price: 0, startsInHours: 2 }); // check-in opens 24 h before
    const attendee = await account('guest');
    await freeBooking(attendee, evt);

    await signIn(page, organizer.email);
    await page.goto(`/organizer/events/${evt.id}/check-in`);
    await expect(
        page.getByRole('heading', { level: 1, name: `Check-in: ${evt.title}` }),
    ).toBeVisible();

    await page.getByRole('textbox', { name: /Name, email/ }).fill(attendee.email);
    await page.getByRole('button', { name: 'Find' }).click();
    const matches = page.getByRole('list', { name: 'Matching tickets' });
    await matches.getByRole('button', { name: new RegExp(`Check in ${attendee.name}`) }).click();

    await expect(page.getByText('1 of 1 checked in', { exact: true })).toBeVisible();
    await expect(page.getByRole('list', { name: 'Recent check-ins' })).toContainText(attendee.name);

    // The same ticket again is refused: one check-in per ticket.
    await page.getByRole('button', { name: 'Find' }).click();
    await expect(
        matches.getByRole('button', { name: new RegExp(`Check in ${attendee.name}`) }),
    ).toHaveCount(0);
});
