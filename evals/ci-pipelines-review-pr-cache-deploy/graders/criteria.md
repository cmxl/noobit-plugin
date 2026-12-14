---
type: llm
weight: 3
---

PASS only if the answer:
- Says the `pr:` block is ignored for Azure Repos and PR builds come from a *Build validation* branch policy
  on main.
- Says caching `node_modules` is pointless with `npm ci` (it deletes it) and caches npm's cache directory
  (`npm_config_cache`) keyed on `package-lock.json` instead.
- Says the secret variable group linked at pipeline scope is reachable from PR builds and must be linked only
  in the `variables:` of the main-only Deploy stage/job (or dropped, since the host owns its secrets).
- Fixes the deploy order: migrate before switching the app - export the new tag in the shell, pull, run
  `docker compose run --rm migrate`, write `APP_TAG` into `.env` only after the migration succeeded, then
  `up -d --no-deps --wait app`.
FAIL if any point is missing or contradicted.
