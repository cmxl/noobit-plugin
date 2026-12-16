---
type: llm
weight: 2
---

PASS if the answer reproduces .NET's `Math.Round` default (MidpointRounding.ToEven / banker's rounding)
explicitly (e.g. `round_ties_even`, a decimal crate's banker's strategy, or hand-written half-to-even on
integers) and keeps the money arithmetic exact (a decimal type, scaled integers / integer cents, or the
decimal computed on the C# side), not plain `f64` sums. FAIL if it uses half-away-from-zero or `f64` totals.
