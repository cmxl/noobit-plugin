---
name: frontend-testing-playwright-bff-e2e
description: "Playwright e2e through the cookie BFF: setup-project API login + storageState (auth rate limit), X-XSRF-TOKEN seeding, HTTPS on the real server_name, web-first asserts"
tags: [frontend-testing]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
expected_outcome: >-
  One API login in a setup project saving storageState (gitignored) instead of UI login per test - later login failures are the BFF's auth rate limiter (5/min, all traffic from one IP behind nginx), raised only in the e2e compose config; seeding POST needs X-XSRF-TOKEN from the XSRF-TOKEN cookie (from /api/me, saved after login); HTTPS on a real server_name such as app.e2e.test because __Host- cookies are Secure and the catch-all refuses unknown hosts, ignoreHTTPSErrors gated; web-first expect instead of waitForTimeout/isVisible, unique data per test.
---

We're adding Playwright e2e tests that run against our docker compose stack (nginx → ASP.NET Core BFF with cookie login → Angular SPA). Two issues: the seeding POST in the test returns 400, and after a dozen or so tests the login itself starts failing. Current setup:

```ts
// playwright.config.ts
export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  use: { baseURL: 'http://localhost', ignoreHTTPSErrors: true },
});

// e2e/orders.spec.ts
test.beforeEach(async ({ page }) => {
  await page.goto('/login');
  await page.getByLabel('Email').fill('e2e@example.com');
  await page.getByLabel('Password').fill('Secret123!');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.waitForTimeout(2000);
});

test('a new order shows up in the list', async ({ page, request }) => {
  await request.post('/api/orders', { data: { reference: 'TEST-1', quantity: 1 } });
  await page.goto('/orders');
  expect(await page.getByText('TEST-1').isVisible()).toBe(true);
});
```

How should this be set up? Brief answer.
