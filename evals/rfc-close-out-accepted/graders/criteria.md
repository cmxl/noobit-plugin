---
type: llm
weight: 3
---

PASS only if the answer:
- Sets the Status line to `Accepted <date>`, resolves the Open questions so the section reads "None
  remaining" (optionally noting how each was resolved), and replaces the TBD in Decision with the outcome.
- Says the accepted RFC's decisions get recorded as one or more ADRs in `docs/adr/` (date-named), each
  linking back to the RFC (`../rfc/...`), with the RFC's Decision section linking forward to them
  (`../adr/...`).
- Regenerates the generated `index.md` (at least `docs/rfc/index.md`) with the bundled `regen-index.ps1`
  script rather than editing it by hand.
- Says the agreed tweaks go in before/with the acceptance, and that once Accepted the body is frozen: later
  changes become new ADRs or a superseding RFC (only the status line and Decision ADR links may change).
FAIL if it omits creating cross-linked ADRs, leaves the Open questions as they are, or says the design
section can keep being edited after acceptance.
