---
type: llm
weight: 2
---

PASS only if the answer:
- Says not to edit the accepted record's body: the old file keeps its name and content, and only its Status
  line changes, to `Superseded <date> by [<new title>](<new-file>.md)`.
- Writes a new record in `docs/adr/` named `YYYY-MM-DD-kebab-title.md` (current date, no `0001-`-style
  number) whose Context links back to the superseded record.
- Regenerates `docs/adr/index.md` with the bundled `regen-index.ps1` script instead of editing the index
  row by hand.
FAIL if it rewrites the old record's Decision/Consequences, renames the old file, numbers the new record,
or hand-edits the index.
