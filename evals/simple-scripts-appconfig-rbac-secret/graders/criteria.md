---
type: llm
weight: 2
---

PASS only if the answer:
- Uses one plain `az appconfig kv set` line per key (three lines, a single store variable at the top is
  fine) - no hashtable + foreach, function, `param()` block or try/catch wrapper.
- Authenticates with the signed-in identity: `--auth-mode login` on each line, or once via
  `az configure --defaults appconfig_auth_mode=login`, since the default key auth fails when access keys
  are disabled.
- Does not put the SMTP password as a literal on the command line: `az keyvault secret set --file <path>`,
  or the value from an environment variable / prompt.
FAIL if it loops over a hashtable of settings, omits the login auth mode, or writes
`--value "<the password>"` inline.
