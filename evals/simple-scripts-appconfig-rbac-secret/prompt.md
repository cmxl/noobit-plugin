---
name: simple-scripts-appconfig-rbac-secret
description: "Ad-hoc az commands: one kv set line per key, --auth-mode login on a key-less App Configuration store, no secret literal on the command line"
tags: [simple-scripts]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

I need to change some config for production. Our App Configuration store is `appcs-shop-prod` (we turned off
access keys, everything goes through Entra ID / RBAC), label `Production`. Set these keys:
`Checkout:TimeoutSeconds` = 45, `Checkout:MaxRetries` = 4, `Features:NewCart` = true.
Also put the new SMTP password into Key Vault `kv-shop-prod` as secret `Smtp--Password` - I have the
password from the provider. Give me the PowerShell (pwsh) commands to run.
