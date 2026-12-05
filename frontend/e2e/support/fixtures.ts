import { expect, test as base, type Page } from '@playwright/test';
import { password } from './api';

/**
 * Every test fails if the browser blocks anything under the web app's content policy: the policy
 * (vite.config.ts) is only proven right by running the real app under it.
 */
export const test = base.extend<{ cspViolations: string[] }>({
    cspViolations: [
        async ({ page }, use) => {
            const violations: string[] = [];
            page.on('console', (message) => {
                if (message.type() === 'error' && /Content Security Policy/i.test(message.text())) {
                    violations.push(message.text());
                }
            });
            await page.addInitScript(() => {
                document.addEventListener('securitypolicyviolation', (e) =>
                    console.error(
                        `Content Security Policy violation: ${e.violatedDirective} blocked ${e.blockedURI}`,
                    ),
                );
            });
            await use(violations);
            expect(violations, 'the app ran into its own content policy').toEqual([]);
        },
        { auto: true },
    ],
});

export { expect };

/** Signs in through the sign-in page and waits for the app to show it. */
export async function signIn(page: Page, email: string, secret = password): Promise<void> {
    await page.goto('/login');
    await page.getByLabel('Email').fill(email);
    await page
        .getByLabel(/^Password/)
        .and(page.locator('input'))
        .fill(secret);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.getByRole('button', { name: /Account menu/ })).toBeVisible();
}
