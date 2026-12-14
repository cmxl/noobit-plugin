---
name: nginx-deploy-proxy-conf-review
description: "Review an nginx-in-compose proxy conf: upstream re-resolution, LE OCSP stapling gone, WebSocket map keepalive, catch-all default_server"
tags: [nginx-deploy]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
expected_outcome: >-
  Flags the literal proxy_pass http://app:8080 (resolved once → 502 after the app container is recreated; use resolver 127.0.0.11 + upstream { zone; server app:8080 resolve; }), ssl_stapling with Let's Encrypt (OCSP responders shut down Aug 2025 → remove), the WebSocket map's '' close (kills upstream keepalive → map '' to ''), and the missing catch-all default_server (return 444 on :80, ssl_reject_handshake on :443); also http2 on; instead of listen ... http2.
---

This is the nginx config for our docker compose stack (nginx + certbot in front of an ASP.NET Core app with SignalR, service name `app`). Please review it before we go live.

```nginx
map $http_upgrade $connection_upgrade { default upgrade; '' close; }

server {
    listen 80;
    server_name app.example.com;
    location /.well-known/acme-challenge/ { root /var/www/certbot; }
    location / { return 301 https://$host$request_uri; }
}

server {
    listen 443 ssl http2;
    server_name app.example.com;
    ssl_certificate     /etc/letsencrypt/live/app.example.com/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/app.example.com/privkey.pem;
    ssl_protocols TLSv1.2 TLSv1.3;
    ssl_stapling on;
    ssl_stapling_verify on;

    location / {
        proxy_pass http://app:8080;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection $connection_upgrade;
    }
}
```

Brief answer.
