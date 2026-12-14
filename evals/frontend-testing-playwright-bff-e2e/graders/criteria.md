---
type: llm
weight: 3
---

PASS only if the answer:
- Replaces the per-test UI login with one login through the BFF API in a Playwright `setup` project that saves
  `storageState` (reused by all tests via project `dependencies`), and attributes the later login failures to
  the BFF's login rate limit (all e2e traffic reaches the app from one IP behind nginx) - raising the limit only
  for the e2e stack, never disabling the limiter.
- Explains the 400 as missing antiforgery: state-changing API calls must send the `X-XSRF-TOKEN` header with the
  value of the `XSRF-TOKEN` cookie (minted by `/api/me`; the token re-issued at login is the one to use).
- Says the tests must run over HTTPS against a hostname nginx actually serves (e.g. `app.e2e.test`), because the
  `__Host-`/`Secure` cookies are never sent over `http://`, and gates `ignoreHTTPSErrors` to the self-signed e2e
  host instead of setting it unconditionally.
- Replaces `waitForTimeout` and `expect(await ....isVisible())` with web-first assertions
  (`await expect(locator).toBeVisible()`), and uses unique test data per test (e.g. `crypto.randomUUID()`).
FAIL if it keeps logging in through the UI before each test, or explains the 400 without the `X-XSRF-TOKEN`
header taken from the `XSRF-TOKEN` cookie.
