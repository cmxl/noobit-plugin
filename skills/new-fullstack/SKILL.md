---
name: new-fullstack
description: Scaffold a new full-stack solution — ASP.NET Core cookie-BFF + Angular + Docker + docs skeleton
argument-hint: "<ProjectName> [postgres|mssql|sqlite] [--rabbitmq]"
disable-model-invocation: true
---

Arguments given: "$ARGUMENTS". The first token is the project name — if it is blank, ask me for the project name before doing anything (that is the one allowed question). Database: postgres, unless the arguments contain `mssql` or `sqlite`. Add RabbitMQ wiring only if the arguments contain `--rabbitmq`. Scaffold the solution in the current directory.

Load these skills first and follow them exactly (they ship with the noobit plugin — fully qualified names are `noobit:<name>`): `aspnet-backend`, `bff-security`, `fusioncache-redis`, `data-access` plus the matching provider skill (`mssql`/`postgres`/`sqlite`), `docker`, `nginx-deploy`, `dotnet-testing`, `docs-maintenance`, `adr`, `ci-pipelines`. For the frontend also load `noobit:angular-ngrx-state`, `noobit:frontend-testing` (both ship with this plugin) and `angular-new-app` (**external** — official Angular Team skill; if it is not installed, scaffold the Angular app with the Angular CLI directly and note the missing skill). Use my stack defaults throughout; do not ask configuration questions. When pinning package versions in `Directory.Packages.props` and `package.json`, check the current stable versions (nuget.org / npm / the official docs listed in the skills) instead of relying on memory.

Invoking this command **is** the approved design: the stack defaults are the decisions, so skip superpowers brainstorming/design-approval gates and proceed straight to scaffolding.

Create:

1. **Solution layout**: `src/<Name>.Api` (net10.0 BFF host, feature folders, minimal APIs, ProblemDetails, health checks, OpenTelemetry stub, Serilog with bootstrap logger + `UseSerilogRequestLogging` + appsettings-driven config per `aspnet-backend`), `src/<Name>.Domain`, `tests/<Name>.Tests`, `tests/<Name>.IntegrationTests` (ApiFixture with Testcontainers + Respawn, one passing smoke test); every test project references `Microsoft.Testing.Extensions.CodeCoverage` (CI collects coverage solution-wide and exits 5 without it). Repo-root build files per `aspnet-backend`: `global.json` (SDK pin), `Directory.Build.props` (Nullable, ImplicitUsings, TreatWarningsAsErrors, LangVersion latest), `Directory.Packages.props` (central package management — all versions there, csproj references version-less), and `Directory.Build.rsp` containing at least `-maxcpucount`, `-nologo`, `-graph`. NuGet lock files on (`RestorePackagesWithLockFile` per `aspnet-backend`, `RuntimeIdentifiers` `linux-x64;linux-arm64` in `Directory.Build.props`; restores stay RID-less) — run the first `dotnet restore` so the `packages.lock.json` files exist before the initial commit (CI restores with `--locked-mode`). A local tool manifest: `dotnet new tool-manifest` + `dotnet tool install dotnet-ef` (version matching EF Core).
2. **Auth**: cookie BFF exactly per `bff-security` — `__Host-session` cookie, 401/403 events, antiforgery + XSRF cookie middleware, rate-limited `/api/auth/login` + `/api/auth/logout` and the `/api/me` endpoint with a placeholder user store, `RequireAuthorization` by default.
3. **Caching**: FusionCache wired per `fusioncache-redis` (L1+L2+backplane, default entry options, `CacheKeys` class).
4. **Data**: DbContext pool for the chosen provider, one example entity + `IEntityTypeConfiguration`, initial migration, design-time factory.
5. **Frontend**: Angular (latest stable major) app in `web/` (standalone, signals, SCSS, routing), one example SignalStore, HttpClient with XSRF defaults, `/api/me`-driven auth guard + login page skeleton, Vitest configured (with the `@vitest/coverage-v8` devDependency — CI runs `ng test --coverage`), Prettier as a devDependency (the auto-format hook depends on it), Playwright with one smoke e2e.
6. **Hosting**: Dockerfile and `compose.yaml` per `docker` (multi-stage .NET+Angular, non-root, cache mounts; app, db, redis[, rabbitmq]) with the nginx + certbot services and nginx conf per `nginx-deploy`, `compose.dev.yaml` for local dev (published DB/redis ports) loaded via `COMPOSE_FILE` in the local `.env`, nginx/certbot behind `profiles: [prod]` per `docker`/`nginx-deploy`, `.env.example` (with the commented `COMPOSE_FILE=` dev line and `COMPOSE_PROFILES=prod` for the server), `.gitignore`, and an `.editorconfig` that mechanically enforces the C# naming/style rules (`dotnet_naming` rules: PascalCase types/methods/properties/constants, `_camelCase` private fields, `Async` suffix on async methods, interfaces `I`-prefixed; plus file-scoped namespaces, `System` usings first, one type per file) — style lives in tooling, not prose.
7. **Docs**: `docs/` skeleton per `docs-maintenance` (README index, architecture.md with Mermaid container diagram of exactly what was scaffolded, getting-started.md with real commands, security.md, deployment.md, and one ADR recording the stack choice written per the `adr` skill — date-named file plus generated `docs/adr/index.md`) — all cross-referenced.
8. **CI**: `azure-pipelines.yml` per `ci-pipelines` (PR validation: build, unit + integration tests, web build + tests, pending-model-changes gate; no deploy stage until a host exists).
9. **Repo hygiene**: `git init` (no commit yet), a `.gitattributes` (`* text=auto eol=lf`, `*.ps1`/`*.cmd`/`*.bat` `eol=crlf`, common binaries `binary`), and the `.editorconfig` root section with `root = true`, `charset = utf-8`, `end_of_line = lf`, `insert_final_newline = true`, `trim_trailing_whitespace = true` (the auto-format hook only formats C# in repos that have an `.editorconfig`).

Then verify, in this order — nothing is committed until all of it passes:

1. `dotnet build` succeeds with zero warnings (warnings are errors).
2. `dotnet test` passes — the integration smoke test requires Docker; if it isn't running, start it and wait for readiness per `dotnet-testing`; only skip with an explicit note if it can't be started, never fake the result.
3. `npm run build` and `npx ng test --no-watch` succeed in `web/`.
4. Dispatch the **stack-reviewer** agent on the whole scaffold; fix every BLOCKER and MAJOR finding and re-run steps 1–3.
5. Initial commit (`chore: scaffold <Name>`).

Report what was created, the verification results, and the exact commands to run it locally.
