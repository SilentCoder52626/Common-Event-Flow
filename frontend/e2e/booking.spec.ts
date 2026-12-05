import { account, publishedEvent } from './support/api';
import { expect, signIn, test } from './support/fixtures';

test('an attendee finds a free event, books a place and gets a ticket with a QR code', async ({
    page,
}) => {
    const organizer = await account('organizer');
    const evt = await publishedEvent(organizer, { price: 0 });
    const attendee = await account('attendee');

    await signIn(page, attendee.email);
    await page.goto(`/events?q=${encodeURIComponent(evt.title)}`);
    await page
        .getByRole('link', { name: new RegExp(evt.title) })
        .first()
        .click();
    await expect(page.getByRole('heading', { level: 1, name: evt.title })).toBeVisible();

    const booking = page.getByRole('complementary', { name: 'Booking' });
    await booking.getByRole('button', { name: 'One more General' }).click();
    await booking.getByRole('button', { name: 'Continue' }).click();
    await expect(page.getByRole('heading', { level: 1, name: `Book ${evt.title}` })).toBeVisible();
    await page.getByRole('button', { name: 'Book 1 place' }).click();

    await expect(page.getByText('You are booked.')).toBeVisible();
    const ticket = page.getByRole('link', { name: /^Show ticket/ }).first();
    await ticket.click();
    await expect(page.getByRole('img', { name: /^QR code for ticket/ })).toBeVisible();
});
