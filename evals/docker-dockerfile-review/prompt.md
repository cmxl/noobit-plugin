---
name: docker-dockerfile-review
description: "Review a .NET + Angular Dockerfile: manifest-first locked restore with cache mounts, healthcheck binary + /health/ready, exact .NET tags"
tags: [docker]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
expected_outcome: >-
  Restructures to manifest-first COPY (build-config files, csproj + packages.lock.json) → dotnet restore --locked-mode → sources, with RUN --mount=type=cache for NuGet/npm and npm ci after package*.json; flags that the aspnet image has neither curl nor wget (install wget in the final stage, or chiseled + external probe) and that the compose healthcheck should probe /health/ready because compose only gates depends_on/--wait on it and never restarts; pins exact sdk/aspnet patch tags (SDK = global.json) instead of floating 10.0; USER $APP_UID.
---

Here's the Dockerfile for our ASP.NET Core 10 API + Angular SPA. Builds are painfully slow (every small code change re-downloads all NuGet and npm packages), and on the server we deploy with `docker compose up -d --wait`; the db/redis services and nginx use `depends_on: condition: service_healthy`.

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/App.Api/App.Api.csproj
RUN dotnet publish src/App.Api/App.Api.csproj -c Release -o /app

FROM node:24 AS web
WORKDIR /web
COPY web/ .
RUN npm install && npm run build -- --configuration production

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
COPY --from=web /web/dist/app/browser wwwroot/
EXPOSE 8080
HEALTHCHECK CMD curl -f http://localhost:8080/health/live || exit 1
ENTRYPOINT ["dotnet", "App.Api.dll"]
```

What would you change? Brief answer.
