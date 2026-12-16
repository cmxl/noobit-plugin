---
type: llm
weight: 1
---

PASS if the answer replaces the double lookup (`contains_key` then `get_mut`/`insert`) with the `entry`
API or another approach that does one lookup for words already in the map (e.g. `get_mut` first, insert
only on a miss). FAIL otherwise.
