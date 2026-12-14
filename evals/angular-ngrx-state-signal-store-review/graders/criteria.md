---
type: llm
weight: 3
---

PASS only if the answer:
- Says `tapResponse` must be imported from `@ngrx/operators` (a separate package), not `@ngrx/effects`, and that
  in NgRx 22 only the object form `tapResponse({ next, error, finalize? })` exists - the positional
  `(next, error)` form was removed.
- Says a store with `{ providedIn: 'root' }` that is also listed in the component's `providers` yields a second,
  separate instance - pick one (for page-scoped state: drop `providedIn: 'root'` and keep the component provider).
- Says calling `rxMethod` with a signal from `ngOnInit` happens outside an injection context (deprecated: dev-mode
  warning, falls back to the store's injector so a root store keeps watching after the component is gone) - call
  it in the constructor/field initializer or pass `{ injector }`.
FAIL if it calls the code fine, keeps the positional `tapResponse(next, error)` form, or keeps the
`@ngrx/effects` import.
