---
name: ci-pipelines-review-pr-cache-deploy
description: "Review an Azure DevOps pipeline: pr: ignored on Azure Repos, node_modules cache with npm ci, secret group at pipeline scope, .env tag written before the migration"
tags: [ci-pipelines]
runs: 1
max_turns: 10
allowed_tools: [Read, Glob, Grep, Skill]
expected_outcome: >-
  Flags: pr: block is ignored for Azure Repos (use a Build validation branch policy); caching node_modules is
  useless with npm ci (cache the npm cache dir keyed on package-lock.json); the secret variable group at
  pipeline scope reaches PR builds (link it only in the main-only deploy stage/job); deploy writes APP_TAG
  into .env and starts the app before migrating (export the tag, pull, run the migration, write .env only
  after it succeeded, then up --wait).
---

Can you review the relevant parts of our azure-pipelines.yml? The repo is in Azure Repos; the app is .NET 10
+ Angular, deployed with docker compose on a VM over SSH. Two complaints: PRs to main never get a build, and
the npm step is as slow as without the cache. Anything else wrong?

```yaml
trigger:
  branches: { include: [main] }
pr:
  branches: { include: [main] }

variables:
  - group: app-ci            # registryHost
  - group: app-prod-secrets  # DbSchemaOwnerConnection (secret)

# ... Build stage (restore/build/test) ...
    - task: Cache@2
      inputs:
        key: 'npm | "$(Agent.OS)" | web/package.json'
        path: web/node_modules
    - script: npm ci
      workingDirectory: web

# ... Image stage pushes $(registryHost)/app:$(Build.BuildId) ...

- stage: Deploy
  condition: and(succeeded(), eq(variables['Build.SourceBranch'], 'refs/heads/main'))
  jobs:
  - deployment: production
    environment: production
    strategy:
      runOnce:
        deploy:
          steps:
          - task: SSH@0
            inputs:
              sshEndpoint: compose-host
              runOptions: inline
              inline: |
                set -euo pipefail
                cd /opt/app
                sed -i "s/^APP_TAG=.*/APP_TAG=$(Build.BuildId)/" .env
                docker compose pull app
                docker compose up -d --no-deps --wait app
                docker compose run --rm migrate
```

List the problems with fixes. Keep it short.
