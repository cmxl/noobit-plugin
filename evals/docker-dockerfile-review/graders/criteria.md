---
type: llm
weight: 3
---

PASS only if the answer:
- Restructures for layer caching: copy the build-config files and the csproj manifests together with their
  `packages.lock.json` first, run `dotnet restore --locked-mode`, then copy the sources (same shape for npm:
  `package*.json` → `npm ci` → sources), and uses BuildKit cache mounts (`RUN --mount=type=cache,...`) for
  the NuGet (and npm) package caches.
- Says the `aspnet` runtime image ships neither curl nor wget, so this HEALTHCHECK can never pass - install
  wget (or curl) in the final stage, or use a chiseled image with an external probe / copied-in probe binary.
- Says the healthcheck should probe `/health/ready`, not `/health/live`, because under Compose health only
  gates `depends_on: service_healthy` and `up --wait` (Docker/Compose never restarts an unhealthy container).
- Pins exact .NET image tags (e.g. `sdk:10.0.401` matching `global.json`, `aspnet:10.0.12`) instead of the
  floating `10.0`.
FAIL if it only reorders COPY without lock files/locked restore or cache mounts, keeps the curl healthcheck
as is, or keeps `/health/live` for the compose healthcheck.
