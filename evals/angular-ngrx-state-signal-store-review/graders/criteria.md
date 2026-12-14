---
type: llm
weight: 3
---

PASS only if the answer makes all three points (wording may differ; details in parentheses are examples, not requirements):
- `tapResponse` must come from `@ngrx/operators`, not `@ngrx/effects`, and NgRx 22 only has the object form
  `tapResponse({ next, error })` (the positional `(next, error)` form is gone).
- A store with `{ providedIn: 'root' }` that is also listed in the component's `providers` gives the component a second,
  separate instance - keep only one (e.g. drop `providedIn: 'root'` for page-scoped state).
- Calling `rxMethod` with a signal from `ngOnInit` is outside an injection context (deprecated; it falls back to the
  store's injector) - call it in the constructor/field initializer, or pass `{ injector }`.
FAIL if it calls the code fine, keeps the positional `tapResponse(next, error)` form, or keeps the
`@ngrx/effects` import.
