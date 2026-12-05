import { account, password, unique } from './support/api';
import { expect, signIn, test } from './support/fixtures';
import { emailTo, linkIn } from './support/mailpit';

test('a visitor signs up, confirms their email from the inbox and signs in', async ({ page }) => {
    const email = `visitor-${unique()}@e2e.test`;

    await page.goto('/register');
    await page.getByLabel('Full name').fill('Asha Visitor');
    await page.getByLabel('Email').fill(email);
    await page
        .getByLabel(/^Password/)
        .and(page.locator('input'))
        .fill(password);
    await page.getByRole('button', { name: 'Create account' }).click();
    await expect(page.getByRole('heading', { name: 'Check your inbox' })).toBeVisible();

    const mail = await emailTo(email, /confirm|verify/i);
    await page.goto(
        linkIn(mail.text, `${process.env.E2E_WEB_URL ?? 'http://localhost:4173'}/verify-email`),
    );
    await expect(page.getByRole('heading', { name: 'Email confirmed' })).toBeVisible();

    await signIn(page, email);
    await page.getByRole('button', { name: /Account menu/ }).click();
    await page.getByRole('menuitem', { name: 'Your account' }).click();
    await expect(page.getByRole('heading', { name: 'Your account' })).toBeVisible();
    await expect(page.getByText(email)).toBeVisible();
});

test('signing out ends the session', async ({ page }) => {
    const asha = await account('asha');

    await signIn(page, asha.email);
    await page.getByRole('button', { name: /Account menu/ }).click();
    await page.getByRole('menuitem', { name: 'Sign out' }).click();

    await expect(page.getByRole('link', { name: /Sign in|Log in/ }).first()).toBeVisible();
    await page.goto('/bookings');
    await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible();
});
