# ADR 013: TLS in Nginx with its ACME module

- **Status:** proposed
- **Date:** 2026-12-12
- **Deciders:** albertarnason (on [#1392](https://github.com/EDB-Sport/fitlife/issues/1392)), and the group member who approves its PR

Supersedes the Caddy part of [ADR 002](002-azure-container-instances.md). The rest of ADR 002 (one ACI container group, one public port, 443) stands.

## Context

ACI gives no certificate, so ADR 002 put a Caddy sidecar in front of Nginx to get a Let's Encrypt certificate and terminate TLS on 443. That made two reverse proxies in a row: Caddy (443) → Nginx (the API gateway on :80) → the services. Caddy did only that one job, and:

- **Nginx is the course's tool, and Caddy isn't.** IT-arkitektur uses Nginx for load balancing and the circuit breaker (M11, M12). Caddy is nowhere in the course material, so every line of the Caddyfile had to be explained at the exam with nothing behind it. The course's own cloud variant gets TLS from the Application Gateway, which ADR 002 rejected on cost.
- **ADR 002 listed alternatives for the hosting only,** not for how HTTPS is done.
- **Two proxies, two configs, one hop more.** The client address came through `X-Forwarded-For` from Caddy, and Caddy took its own container (0.25 vCPU / 0.3 GB), probes and pinned image.

The image we already pin, `nginx:1.30.7-alpine`, ships `ngx_http_acme_module` 0.4.2, Nginx's own ACMEv2 module (nginx/nginx-acme). Since 0.2.0 it supports the `tls-alpn-01` challenge (RFC 8737), which Let's Encrypt validates inside the TLS handshake on 443, as Caddy did.

## Decision

**Nginx terminates TLS itself, with its ACME module over TLS-ALPN-01 on 443. The Caddy container is removed.**

- `deploy/azure/nginx/acme.conf.template` (http level) declares the issuer: the directory from `ACME_DIRECTORY_URL`, `challenge tls-alpn-01`, and `state_path /var/cache/nginx/acme` on the `acme-data` Azure Files share, so the account key and the certificate survive a stop and a start orders no new certificate (#650).
- `deploy/azure/nginx/tls.listen.template` adds `listen 443 ssl` and the module's certificate to the gateway's one server block, through `include /etc/nginx/conf.d/*.listen;` in `deploy/compose/nginx/default.conf.template`. In compose the glob matches nothing, so compose stays plain HTTP on 80 with the module not loaded.
- `load_module` is only allowed at the top of `nginx.conf`, so the Azure container's command is `/docker-entrypoint.sh nginx -g 'daemon off; load_module modules/ngx_http_acme_module.so;'`. It calls the image's entrypoint itself, because ACI's `command` replaces it and the templates would otherwise not be rendered.
- The module renews in-process and serves the certificate through `$acme_certificate`, so no reload job or sidecar is needed.
- `ACME_DIRECTORY_URL` is a repository variable read by `deploy.yml`. Unset or empty means Let's Encrypt production; set to `https://acme-staging-v02.api.letsencrypt.org/directory` for a first try.
- `deploy/azure/acme-tls.test.sh` proves the configuration against Pebble, Let's Encrypt's test server, in compose: the certificate over TLS-ALPN-01, and the same certificate after a restart.

## Alternatives considered

| Option | Public ports | Containers | Trade-offs |
|---|---|---|---|
| **Nginx + ACME module, TLS-ALPN-01 (chosen)** | 443 | −1 (Caddy gone) | The module is 0.x (first released 2025), a shorter track record than Caddy's. Needs `load_module` through `-g`. TLS-ALPN-01 can't work behind a TLS-terminating proxy, which doesn't apply here. |
| Nginx + ACME module, HTTP-01 | 443 **and 80** | −1 | A second public port; see below. |
| Nginx + certbot sidecar | 443 **and 80** | ±0 | A second public port, and certbot can't signal Nginx in another ACI container, so Nginx needs a periodic reload loop. |
| Nginx `stream` + `ssl_preread` routing `acme-tls/1` to lego or acme.sh | 443 | ±0 | One port, but the stream module, an ACME client container and the same reload problem. |
| Azure Front Door or Application Gateway (managed certificate) | managed | ±0 | The fixed monthly cost ADR 002 rejected. |
| Self-signed certificate | 443 | −1 | A browser warning on the hand-in links. |
| Keep Caddy | 443 | ±0 | No work, but the duplication and the course gap stay. |

**Why not HTTP-01 on a second public port 80:** ACI has no port mapping, so a public 80 is the internal gateway that the MCP server, the member portal and the probes use, and the whole API would be served over plain HTTP unless the gateway moved port. It adds attack surface and breaks ADR 002's one-public-port rule (guarded by `deploy/azure/topology.test.sh`). The only gain is an `http://` → `https://` redirect, which the hand-in links (all `https://`) don't need.

## Consequences

- Easier: one proxy and one config, all in the course's tool and in plain Nginx syntax. One container, one image and one probe pair fewer (−0.25 vCPU / −0.3 GB). On 443, `$remote_addr` is the real client and `$scheme` is `https` without a forwarded header.
- Harder: the module is young (0.x). A first deploy against Let's Encrypt staging lowers the risk; the rollback is reverting the PR. The Azure container needs its own `command` with `-g load_module`, which compose doesn't.
- Must do: the first deploy against Let's Encrypt staging, then empty the `acme-data` share and deploy against production; delete the old `caddy-data` share by hand (a deploy doesn't delete shares the Bicep no longer names).
