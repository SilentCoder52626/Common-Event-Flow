import { defineConfig, devices } from '@playwright/test';

/**
 * End-to-end smoke tests (Phase 10.3): the main journeys in a real browser, against the production
 * build (with its content policy), the real API, SQL Server, Redis and Mailpit. Run them with
 * scripts/test-e2e.sh, which gives the API a throwaway database and the settings below.
 */
const web = process.env.E2E_WEB_URL ?? 'http://localhost:4173';
const api = process.env.E2E_API_URL;
if (!api) {
    throw new Error(
        'Run the end-to-end tests with scripts/test-e2e.sh (it starts a throwaway database for them).',
    );
}
/** Against a deployed environment (scripts/test-staging.sh): nothing is started here. */
const external = process.env.E2E_EXTERNAL === '1';

export default defineConfig({
    testDir: './e2e',
    fullyParallel: false,
    workers: 1, // one browser at a time: the journeys share an API and are quick anyway
    retries: process.env.CI ? 1 : 0,
    timeout: 60_000,
    expect: { timeout: 10_000 },
    reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : [['list']],
    use: {
        baseURL: web,
        trace: 'retain-on-failure',
        screenshot: 'only-on-failure',
        locale: 'en-US',
        timezoneId: 'Asia/Kathmandu',
    },
    projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
    webServer: external
        ? undefined
        : [
              {
                  // The API, with the environment the script exported (throwaway database, Mailpit, test keys).
                  command: 'dotnet run --project ../backend/src/EventFlow.Api --no-launch-profile',
                  url: `${api}/health/ready`,
                  timeout: 240_000,
                  reuseExistingServer: false,
                  stdout: 'ignore',
                  stderr: 'pipe',
              },
              {
                  // The production build, served with a proxy to that API: same origin, as in production.
                  command: 'npx vite build && npx vite preview',
                  url: web,
                  timeout: 240_000,
                  reuseExistingServer: false,
                  env: { VITE_API_PROXY_TARGET: api },
              },
          ],
});
