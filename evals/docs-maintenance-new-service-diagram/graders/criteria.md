---
type: llm
weight: 2
---

PASS only if the answer:
- Draws the architecture as a stable `flowchart TB` (with subgraphs) rather than Mermaid's C4 syntax
  (`C4Container` etc.), or, if it shows C4 at all, explicitly flags C4 as experimental/subject to change
  and recommends the flowchart for durable docs.
- Puts both `accTitle` and `accDescr` in the diagram.
- Lists `messaging.md` (new event/queue) and `deployment.md` (new container/compose service) as docs to
  update alongside `architecture.md`, as part of the same change/commit.
FAIL if it delivers a `C4Container` diagram without any caveat, omits accTitle/accDescr, or leaves out
messaging.md or deployment.md.
