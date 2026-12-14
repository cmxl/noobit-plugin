---
name: angular-ngrx-state-signal-store-review
description: "Review a Signal Store: tapResponse from @ngrx/operators in object form (v22), root store re-provided in a component, rxMethod with a signal outside an injection context"
tags: [angular-ngrx-state]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
expected_outcome: >-
  tapResponse must come from @ngrx/operators (not @ngrx/effects) and since v22 only the object form tapResponse({ next, error, finalize }) exists; a providedIn: 'root' store also listed in component providers creates a second instance (pick one - here feature-scoped component providers); calling rxMethod with a signal in ngOnInit is outside an injection context (deprecated, falls back to the store injector so a root store keeps watching) → call it in the constructor/field initializer or pass { injector }.
---

We're on Angular 22 / NgRx 22. Can you review this store and the page that uses it?

```ts
// orders-store.ts
import { inject } from '@angular/core';
import { patchState, signalStore, withMethods, withState } from '@ngrx/signals';
import { rxMethod } from '@ngrx/signals/rxjs-interop';
import { tapResponse } from '@ngrx/effects';
import { debounceTime, pipe, switchMap, tap } from 'rxjs';

export const OrdersStore = signalStore(
  { providedIn: 'root' },
  withState({ orders: [] as Order[], isLoading: false }),
  withMethods((store, api = inject(OrdersApi)) => ({
    search: rxMethod<string>(
      pipe(
        debounceTime(300),
        tap(() => patchState(store, { isLoading: true })),
        switchMap((query) =>
          api.search(query).pipe(
            tapResponse(
              (orders) => patchState(store, { orders, isLoading: false }),
              (err) => { console.error(err); patchState(store, { isLoading: false }); },
            ),
          ),
        ),
      ),
    ),
  })),
);

// orders-page.ts
@Component({ selector: 'app-orders-page', providers: [OrdersStore], templateUrl: './orders-page.html' })
export class OrdersPage implements OnInit {
  readonly store = inject(OrdersStore);
  readonly query = signal('');

  ngOnInit() {
    this.store.search(this.query);
  }
}
```

Brief answer.
