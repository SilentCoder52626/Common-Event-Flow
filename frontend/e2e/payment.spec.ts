import { account, publishedEvent } from './support/api';
import { expect, signIn, test } from './support/fixtures';

test('an attendee books a paid place, pays on the test gateway and comes back booked', async ({
    page,
}) => {
    const organizer = await account('organizer');
    const evt = await publishedEvent(organizer, { price: 500 });
    const attendee = await account('payer');

    await signIn(page, attendee.email);
    await page.goto(`/events/${evt.slug}`);
    const booking = page.getByRole('complementary', { name: 'Booking' });
    await booking.getByRole('button', { name: 'One more General' }).click();
    await booking.getByRole('button', { name: 'Continue' }).click();
    await page.getByRole('button', { name: 'Reserve 1 place' }).click(); // paid places are held while you pay

    // Held, awaiting payment: pay with the simulated provider (test money).
    await expect(page.getByText('Awaiting payment')).toBeVisible();
    await page.getByRole('radio', { name: /Simulated payment/ }).check();
    await page.getByRole('button', { name: /^Pay NPR\s?500\.00$/ }).click();

    await expect(page.getByRole('heading', { name: 'Test payment' })).toBeVisible();
    await page.getByRole('button', { name: /^Pay NPR/ }).click();

    // Back on the booking, which the platform confirms only after checking with the provider.
    await expect(page.getByText(/Payment of NPR\s?500\.00 received\./)).toBeVisible({
        timeout: 20_000,
    });
    await expect(page.getByText('You are booked.')).toBeVisible();
});
