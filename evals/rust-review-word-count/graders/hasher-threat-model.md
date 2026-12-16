---
type: llm
weight: 2
---

PASS if the answer ties the hasher to the threat model: a fast non-DoS-resistant hasher (Fx/foldhash/
ahash) is fine for the CLI on trusted logs, but the service hashing customer-controlled words keeps std's
SipHash `RandomState` (or another HashDoS-resistant choice). Also PASS if it keeps std's hasher everywhere
and says why. FAIL if it recommends a fast hasher for the customer-input case without that caveat.
