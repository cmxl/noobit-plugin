---
type: llm
weight: 3
---

PASS only if the answer:
- Says the literal `proxy_pass http://app:8080` is resolved once at startup/reload, so after the app container
  is recreated (redeploy, new IP) nginx returns 502 - and fixes it with Docker's DNS `resolver 127.0.0.11`
  plus runtime re-resolution (`upstream app { zone ...; server app:8080 resolve; }`, or an equivalent
  variable-based `proxy_pass`).
- Says to remove `ssl_stapling` because Let's Encrypt shut down its OCSP responders (2025) - stapling is
  useless/no-op for LE certificates.
- Says the WebSocket map's `'' close` sends `Connection: close` on every plain request and disables upstream
  keepalive, and maps `''` to `''` instead.
- Adds a catch-all `default_server` (unknown Host on :80 → `return 444`, unknown SNI on :443 →
  `ssl_reject_handshake on`) so the app's server block doesn't answer every Host header.
FAIL if it calls the config fine apart from generic hardening, or keeps `ssl_stapling on` / the `'' close` map.
