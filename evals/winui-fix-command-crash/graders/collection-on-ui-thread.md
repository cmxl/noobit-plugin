---
type: llm
weight: 1
---

PASS if the answer moves the `ObservableCollection` mutation out of `Task.Run` (parsing may stay off-thread; items are added on the UI thread after the await) and names the wrong-thread problem (RPC_E_WRONG_THREAD or equivalent). FAIL otherwise.
