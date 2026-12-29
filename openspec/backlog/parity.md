# nginx-proxy ↔ DockYarp parity matrix

**Source of truth** for feature parity. `docs/architecture.md` keeps only a short summary that links here.
Each gap links to its backlog item in [`items/`](items/). Built from a direct read of the real nginx-proxy
sources (`nginx-proxy`, `docker-gen`, `acme-companion`) plus DockYarp's `openspec/specs/` and label parser.

**Legend:** ✅ implemented · ⚠️ partial / runtime-unvalidated · ⛔ deferred (see item) · ➕ DockYarp extension
· 🚫 non-goal (architectural, see bottom).

> **Re-analysis 2026-07-31** (fresh read of `nginx.tmpl` + `docs/` + docker-gen `internal/`): the tables below
> track *which features exist*; the **Configuration source** section below tracks *how config is read* — a
> distinct axis that surfaced the env-var gap.
>
> **Re-comparison 2026-08-05** (deep 3-source read: `nginx.tmpl`, all 43 `test/` behavioral tests, docker-gen
> engine): confirmed the matrix — **no major untracked feature**. Surfaced 3 minor gaps, now tracked as
> low/medium items (**all three now shipped**): `add-forwarded-ssl-headers` (X-Forwarded-Ssl / X-Original-URI),
> `add-ssl-policy-elb-presets` (AWS ELB `SSL_POLICY` presets), `add-per-vhost-http2-toggle` (per-vhost
> `http2.enable`). Deliberate diffs kept
> as-is: `NON_GET_REDIRECT` (DockYarp uses 308 for all methods), `ACME_HTTP_CHALLENGE_LOCATION=legacy`.
>
> **Re-comparison 2026-12-11** — the **first pass to read `acme-companion`** (both earlier passes covered only
> `nginx-proxy` + `docker-gen`, which is how "issue a certificate when a container appears" went unnoticed until
> `acme-provision-on-route-change`). Also re-read `nginx.tmpl`, the README configuration summary and the docker-gen
> invocation. Outcome: the new **ACME (acme-companion)** section below; three rows downgraded after a code check
> (provided certificates without ACME labels, global-only mTLS CA, network events); acme-companion's container
> side-effects (restart, hooks) added to the non-goals.

## Configuration source

nginx-proxy reads config from a container's **environment variables** (the canonical channel — the `VIRTUAL_*`
family is **env-only**) **and** a separate namespaced **label** set (`com.github.nginx-proxy.nginx-proxy.*`).
docker-gen exposes both `.Env` and `.Labels` with no precedence — the template decides.

| Source | nginx-proxy | DockYarp | Status | Notes / item |
|---|---|---|---|---|
| Container **environment variables** (`-e VIRTUAL_HOST=…`) | canonical for `VIRTUAL_*`, `CERT_NAME`, `NETWORK_ACCESS`, `SERVER_TOKENS`, `EXTERNAL_*_PORT`, per-vhost `HTTPS_METHOD`/`HSTS`/`SSL_POLICY`/`ENABLE_HTTP_ON_MISSING_CERT` | read via per-container inspect; **env wins over label** | ✅ | Live round-trip validated by the Aspire e2e: an env-only backend is routed, and an env var overrides a same-named label. |
| Container **labels** | namespaced `com.github.nginx-proxy.nginx-proxy.*` (loadbalance, keepalive, ssl_verify_client, http2/3, non-get-redirect, trust-default-cert, debug-endpoint) | reads config as labels (nginx-proxy env names + `DOCKYARP_*`); accepts the namespaced `loadbalance` + `ssl_verify_client` as aliases (native `DOCKYARP_*` wins) | ✅ | The two namespaced labels with a per-route target are aliased (value-translated); the other six map to global/unimplemented features (`non-get-redirect`, per-vhost `http2/3`, `trust-default-cert`/`debug-endpoint` global; `keepalive` is intentionally not aliased — DockYarp exposes `DOCKYARP_MAX_CONNECTIONS` instead). |
| Mounted **files** (certs, htpasswd, dhparam, vhost.d, conf.d) | extensive | certs + htpasswd + static JSON config | ⚠️/➕ | DockYarp uses structured config/overrides, not raw nginx files (see Ops row). |

## Routing

| Feature (nginx-proxy) | Status | Notes / item |
|---|---|---|
| `VIRTUAL_HOST`, host/path routing, clusters, load balancing | ✅ | RR / least-requests / power-of-two-choices / random / first-alphabetical. |
| Replica aggregation (one endpoint per container per cluster) | ✅ | |
| Upstream failover (`proxy_next_upstream error`, passive `max_fails`/`fail_timeout`) | ✅ | A connect failure (refused/unreachable/unresolved) is replayed on another replica, each at most once, never after the backend received the request; the failed replica is skipped 10 s (`DockYarpConnectFailure` passive policy on every cluster). Connect timeouts are not failed over. |
| Multiple hosts per container (`VIRTUAL_HOST=a,b`) | ✅ | Comma-separated. |
| Host precedence (exact over wildcard) | ✅ | nginx `server_name` semantics; longest path prefix wins. |
| `VIRTUAL_HOST_MULTIPORTS` | ✅ | YAML host→path→{port,proto,dest}. |
| `DEFAULT_HOST` / catch-all + default response | ✅ | Default status configurable. |
| Priority (`DOCKYARP_PRIORITY`) | ➕ | Extension; orders within a host (does not override host specificity). |
| Wildcard host — leading `*.suffix` (any depth) | ✅ | Multi-level: `*.local` matches `app.local` and `a.b.local` (YARP + RouteMatcher). |
| Wildcard host — trailing `foo.bar.*` | ✅ | Custom `MatcherPolicy` (`DockYarpHostMatcherPolicy`) over route metadata. |
| Regex host `~^…$` (`VIRTUAL_HOST`) | ✅ | `MatcherPolicy` over route metadata; compiled/cached regex, ReDoS-bounded. |
| `VIRTUAL_DEST` path rewrite (arbitrary, e.g. `/api`→`/v2`) | ✅ | Strip + prepend via YARP transforms. |
| Regex `VIRTUAL_PATH` (location) | ✅ | `MatcherPolicy` over route metadata; compiled/cached regex, ReDoS-bounded. |
| `DEFAULT_ROOT` arbitrary fallback (return/redirect) | ✅ | Status or templated redirect (`$scheme`/`$host`/`$request_uri`); `Routing:DefaultResponseLocation`. |
| Raw-IP `VIRTUAL_HOST` | ✅ | Bare IPv4 matched exactly; IPv6 literal is a caveat. |
| Client-affinity / `ip_hash` (`loadbalance` label) | ✅ ➕ | `DOCKYARP_AFFINITY=ip-hash` (custom `ISessionAffinityPolicy`, stateless, no Data Protection) is the direct parity mechanism; `cookie`/`custom-header` (YARP's own encrypted policies, DP-gated) are a superset beyond nginx-proxy's own ceiling — open-source nginx has no cookie-based sticky-session mechanism at all. |

## Protocols

| Feature | Status | Notes / item |
|---|---|---|
| `VIRTUAL_PROTO` http/https | ✅ | |
| WebSocket | ✅ | YARP default. |
| HTTP/2 | ✅ | Configurable protocols (global) + per-vhost `DOCKYARP_HTTP2` toggle (ALPN restricts a host to HTTP/1.1). |
| `VIRTUAL_PROTO=grpc` | ✅ | grpc/grpcs → HTTP/2-exact cluster (trailers forwarded). E2E round-trip proven (`e2e-grpc-passthrough`). |
| `VIRTUAL_PROTO` fastcgi / uwsgi | 🚫 | Non-HTTP upstreams — out of scope. |
| HTTP/3 (QUIC) | ⚠️ | Config toggle; needs MsQuic runtime → [`finish-http3`](items/finish-http3.md). |

## TLS

| Feature | Status | Notes / item |
|---|---|---|
| ACME HTTP-01, renewal, SNI, self-signed fallback | ⚠️ ➕ | Single-domain `LETSENCRYPT_HOST` only — a comma-separated list is sent as one invalid ACME identifier → [`fix-letsencrypt-host-multi-domain`](items/fix-letsencrypt-host-multi-domain.md); details in the ACME section below. HTTPS on 8443. Issuance follows route changes (debounced `Tls:ProvisioningDebounce`, non-overlapping passes, per-host failure backoff) like acme-companion's `docker-gen -watch -notify`; `Tls:CheckInterval` is the renewal cadence. **Note**: in the nginx-proxy world ACME issuance + `LETSENCRYPT_HOST/EMAIL` are the separate **acme-companion** container; DockYarp does this in-process → superset. |
| ACME HTTP-01 challenge options (`ACME_HTTP_CHALLENGE_LOCATION`/accept-unknown-host) | ✅ | `Tls:Http01ChallengeEnabled` (default true) toggles serving (`false`→404). Accept-unknown-host is inherent: the token-keyed store serves challenges independent of host routing (only tokens DockYarp is provisioning). Middleware unit-tested. |
| Provided certs (PEM/PFX), wildcard-parent selection | ⚠️ | Served via SNI, but a host gets TLS metadata only from `LETSENCRYPT_HOST`/`CERT_NAME`: a mounted `<host>.crt` alone gives no HTTP→HTTPS redirect and no HSTS, and `HTTPS_METHOD`/`HSTS`/`SSL_POLICY` are ignored (nginx-proxy enables all of it from the file's presence) → [`add-https-from-provided-certificates`](items/add-https-from-provided-certificates.md). |
| `HTTPS_METHOD` (redirect/noredirect/nohttp/nohttps) | ✅ | Redirect gated on real cert availability. |
| HSTS (preload + per-host `HSTS`) | ✅ | |
| SNI certificate selection | ✅ | Validated by the Aspire e2e (step-ca). |
| Min TLS version / ciphers / protocols | ⚠️ | Wired as config; cipher allow-list Linux/macOS only. |
| `CERT_NAME` shared/SAN cert | ✅ | `CERT_NAME` pins a named shared certificate in SNI selection; the host is not ACME-provisioned. |
| `default.crt` + `TRUST_DEFAULT_CERT` + `ENABLE_HTTP_ON_MISSING_CERT` | ✅ | Operator `default.crt`/`.key` preferred; `Security:TrustDefaultCert` (500 on untrusted) + `Security:EnableHttpOnMissingCert`, each **overridable per host** via `TRUST_DEFAULT_CERT` (also the namespaced `…trust-default-cert` label) / `ENABLE_HTTP_ON_MISSING_CERT`. |
| `SSL_POLICY` presets — global default | ✅ | `Tls:SslPolicy` Mozilla Modern/Intermediate/Old **and** the classic AWS ELB names → version + ciphers (mapping unit-tested; the per-SNI negotiation is proven live by the per-vhost e2e — same handshake path). ELB names are clamped to DockYarp's TLS 1.2 floor (1.3 for the 1.3-only policy) with best-effort ciphers; FIPS/PQ/RFC 9151 variants are intentionally not mapped. |
| `SSL_POLICY` per-vhost override (`-e`/label) | ✅ | Recognized per-container + applied per-SNI; live e2e: a `Mozilla-Modern` host refuses a TLS 1.2 handshake while a global-posture host accepts it. |
| OCSP stapling (`.chain.pem`) | ⛔ | → [`add-ocsp-stapling`](items/add-ocsp-stapling.md). Lower value since Let's Encrypt ended OCSP (2025); only matters for CAs that still run OCSP. |
| ACME DNS-01 | ✅ ➕ | `DOCKYARP_ACME_CHALLENGE=dns-01` via RFC 2136 (Dynamic DNS Update) — a self-hosted-DNS provider, not a commercial API, chosen so it needs no third-party account; also unlocks wildcard `LETSENCRYPT_HOST` issuance (HTTP-01 cannot). |
| DH params (`DHPARAM_*`, per-vhost) | ✅ | Closed by assessment, not by a built feature: no platform (Windows SChannel, Linux/macOS `CipherSuitesPolicy`) exposes DH-group parameters at the application level, and TLS 1.3 (DockYarp's default) doesn't use classic DH at all. See `docs/tls-acme.md`. |

## ACME (acme-companion)

acme-companion is a separate container (acme.sh driven by docker-gen); DockYarp does the same work in-process.
Per-container variables below are read from the proxied container, globals from the companion.

| Feature (acme-companion) | Status | Notes / item |
|---|---|---|
| Issuance when a container appears / at startup (`docker-gen -watch -notify`) | ✅ | Provisioning follows route changes (debounced, non-overlapping, per-host failure backoff). |
| Periodic check (`CERTS_UPDATE_INTERVAL`, 1 h) | ✅ | `Tls:CheckInterval` (12 h default). |
| `ACME_HOST` / `ACME_EMAIL` (canonical names) | ⛔ | Only the legacy `LETSENCRYPT_HOST`/`LETSENCRYPT_EMAIL` are read → [`add-acme-host-env-names`](items/add-acme-host-env-names.md). |
| Multi-domain list in `ACME_HOST` (SAN cert per container) + `ACME_SINGLE_DOMAIN_CERTS` | ⛔ | Bug: the raw list becomes one invalid identifier → [`fix-letsencrypt-host-multi-domain`](items/fix-letsencrypt-host-multi-domain.md). |
| `DEFAULT_EMAIL` | ✅ | `Tls:ContactEmail`. |
| `ACME_CA_URI` (global) | ✅ | `Tls:AcmeDirectoryUri`. **Divergence**: DockYarp defaults to Let's Encrypt **staging**, acme-companion to production. |
| `ACME_CA_BUNDLE` (private ACME CA trust) | ✅ | Standard .NET/OpenSSL trust (`SSL_CERT_FILE`/`SSL_CERT_DIR`), as the step-ca e2e does. |
| `ACME_CHALLENGE=DNS-01` + `ACMESH_DNS_API_CONFIG` (150+ providers) | ⚠️ | DNS-01 via RFC 2136 only → [`add-dns01-providers`](items/add-dns01-providers.md). |
| External Account Binding (`ACME_EAB_KID`/`ACME_EAB_HMAC_KEY`, `ZEROSSL_API_KEY`) | ⛔ | ZeroSSL / Google Trust Services / Sectigo unusable → [`add-acme-external-account-binding`](items/add-acme-external-account-binding.md). |
| `ACME_CERT_PROFILE` + renewal timing (`ACME_RENEW_AFTER`) | ⚠️ | Fixed `Tls:RenewBeforeExpiry` margin, no profile → [`add-acme-cert-profiles-and-ari`](items/add-acme-cert-profiles-and-ari.md). |
| Per-container `LETSENCRYPT_TEST`, `ACME_CA_URI`, `ACME_KEYSIZE`/`DEFAULT_KEY_SIZE`, `ACME_PREFERRED_CHAIN`, `ACME_RENEW_PRIVATE_KEYS`/`RENEW_PRIVATE_KEYS` | ⛔ | Global settings only; leaf key always ECDSA P-256, new key on each renewal → [`add-per-container-acme-settings`](items/add-per-container-acme-settings.md). |
| `ACME_OCSP` (OCSP Must-Staple extension) | 🚫 | Let's Encrypt ended OCSP (2025); see the OCSP stapling row in TLS. |
| `force_renew` / `signal_le_service` utilities | ⛔ | → [`add-acme-force-renew`](items/add-acme-force-renew.md). |
| `cert_status` utility | ✅ | `/api/certs` + dashboard. |
| `CREATE_DEFAULT_CERTIFICATE` | ✅ | Self-signed default certificate generated when none is provided. |
| `DHPARAM_BITS` / `DHPARAM_SKIP` | ✅ | Closed by assessment (see DH params row in TLS). |
| `DOCKER_HOST` / `DOCKER_TLS_VERIFY` / `DOCKER_CERT_PATH` / `DOCKER_CONTAINER_FILTERS` | ✅ | Shared with discovery (`Docker:*`). |
| `FILES_UID`/`FILES_GID`/`FILES_PERMS`/`FOLDERS_PERMS` | ✅ | Non-root image writes its own files; private keys optionally encrypted at rest. |
| `ACME_HTTP_CHALLENGE_LOCATION` / `RELOAD_NGINX_ONLY_ONCE` / `NGINX_PROXY_CONTAINER` / `NGINX_DOCKER_GEN_CONTAINER` | 🚫 | nginx/companion plumbing; nothing to reload or locate in a single process. |
| `ACME_RESTART_CONTAINER`, `ACME_PRE_HOOK`/`ACME_POST_HOOK`, standalone certs (`ACME_STANDALONE_CERTS`) and `ACME_HOST` without `VIRTUAL_HOST` | 🚫 | See non-goals. |

## mTLS / Auth / Access control

| Feature | Status | Notes / item |
|---|---|---|
| Mutual TLS (`DOCKYARP_CLIENT_CERT` + CA), per-host enforcement | ✅ | CA validation + enforcement; handshake proven by the Aspire e2e (step-ca). |
| Per-vhost client CA / CRL (`<VIRTUAL_HOST>.ca.crt`, `<VIRTUAL_HOST>.crl.pem`) | ⛔ | Only the global `Tls:ClientCaCertificatePath`/`Tls:ClientCrlPath` exist → [`add-per-host-mtls-ca`](items/add-per-host-mtls-ca.md). |
| Basic Auth (`DOCKYARP_AUTH_*` labels) | ✅ | Label-based. |
| `ssl_verify_client=optional` passthrough + CRL + global CA | ✅ | A verified client cert is forwarded to the backend as `X-SSL-Client-Verify: SUCCESS` + `X-SSL-Client-S-DN`/`I-DN` (client-supplied values stripped). `optional` is genuinely non-blocking — the handshake is per-host (`required` strict / `optional` permissive / `none` not prompted), an untrusted/revoked cert never drops the connection, and the backend receives `FAILED`/`NONE` to decide for itself. `Tls:ClientCrlPath` (global, matching the existing global-only CA) rejects a revoked certificate alongside the CA-chain check. Proven end-to-end against a real TLS handshake, not just unit-tested (`add-mtls-optional-passthrough`, `add-mtls-optional-crl`). |
| htpasswd files (per vhost + per path) | ✅ | bcrypt / apr1 / SHA1; `Security:HtpasswdDirectory`; hot-reloaded. |
| `NETWORK_ACCESS=internal` (403 for external clients) | ✅ | Per-route client-IP gate; configurable `Security:InternalRanges`. |

## Headers & proxying

| Feature | Status | Notes / item |
|---|---|---|
| `X-Forwarded-*` / `X-Real-IP` / Host / downstream-proxy trust | ✅ | For/Proto/Host/Port + Real-IP; `TRUST_DOWNSTREAM_PROXY` honored. |
| `X-Forwarded-Ssl` (`on`/`off`) + `X-Original-URI` | ✅ | `ForwardedHeadersTransform` sets `X-Forwarded-Ssl` (mirrors the forwarded proto, respects trust) + `X-Original-URI` (the real original path+query, non-spoofable). Integration-tested. |
| `client_max_body_size` (`DOCKYARP_MAX_BODY_SIZE`) | ✅ | Global `Proxy:MaxRequestBodySize` (default 30 MB, nginx 1 MB; `0` = unlimited), overridden per container. A declared oversized body is refused with `413` before the backend is contacted. |
| Proxy timeouts (`DOCKYARP_PROXY_TIMEOUT`) | ✅ | Per-cluster activity timeout. |
| Backend keepalive / connection pooling (`keepalive` label) | ✅ | Per-cluster `DOCKYARP_MAX_CONNECTIONS` → YARP `HttpClientConfig.MaxConnectionsPerServer` (unset = default pooling). YARP already keeps/reuses backend connections dynamically, so nginx's idle-count `keepalive` maps to a connection **cap**, not a 1:1 port; the namespaced `keepalive` label is intentionally not aliased. |
| gzip response compression | ✅ | gzip + brotli, on by default; `Compression:Enabled`. |
| httpoxy mitigation (strip inbound `Proxy` header) | ✅ | Stripped in the forwarded-headers transform. |
| PROXY protocol (`ENABLE_PROXY_PROTOCOL`) + real client IP | ✅ | `Server:EnableProxyProtocol` accepts a PROXY v1/v2 header on the edge listeners and sets the connection's remote endpoint to the real client (feeding `X-Forwarded-For`/`X-Real-IP`). Parser + connection middleware unit-tested; the live v1/v2 edge path is covered end-to-end by `ProxyProtocolTests` (a dedicated `Server:EnableProxyProtocol` instance). External ports were already done. |
| `NON_GET_REDIRECT` (307/308 for non-GET) | ✅ | DockYarp redirects with 308 (method-preserving) for all methods; no separate knob needed. |
| Response buffering | 🚫 | YARP streams by design. |

## Discovery & network

| Feature | Status | Notes / item |
|---|---|---|
| Network selection (preferred network, skip Swarm `ingress`) | ✅ | Same default as nginx-proxy (first reachable network by name). `Docker:PreferredNetwork` and, per container, `DOCKYARP_NETWORK` decide; a guess between several networks is reported. |
| Health-aware (exclude unhealthy/starting; react to `health_status`) | ✅ | Deliberate difference: nginx-proxy ignores health. A host with no ready container answers `503` with `Retry-After`; `Docker:RouteStartingContainers` routes to starting ones. |
| Network attach/detach events (docker-gen `-event-filter event=connect/disconnect`) | ⛔ | Only `container` events are mapped; `docker network connect` after start is missed until an unrelated reconcile → [`add-network-event-reconcile`](items/add-network-event-reconcile.md). |
| `DOCKER_CONTAINER_FILTERS` (scope discovery) | ✅ | `Docker:ContainerFilters` (map key→values) applied to the authoritative container listing. |
| Host-network-mode backends | ✅ | `Docker:HostAddress` targets the host on `VIRTUAL_PORT`; skipped with a warning if unset. Live reachability proven end-to-end (`HostNetworkModeTests`, `tests/DockYarp.E2E.Tests/`) — Docker Desktop requires its "Enable host networking" beta setting, native Linux CI needs none. |
| IPv6 listeners (`ENABLE_IPV6`) + `PREFER_IPV6_NETWORK` | ✅ | Edge listens dual-stack by default (Kestrel `ListenAnyIP` on `[::]`, no toggle needed); `Docker:PreferIpv6` forwards to a backend's IPv6 address (single family, IPv4/IPv6 fallback). Live IPv6-network e2e deferred. |
| Multi-network attach / unreachable-network resilience | ✅ | `Docker:ProxyNetworks` → reachability-aware selection; unreachable backends skipped. **Auto-detected** from the proxy's own networks when unset (`add-network-self-detection`, self-inspection via `HOSTNAME`). Live skip-unreachable check proven end-to-end (`MultiNetworkTests`, `tests/DockYarp.E2E.Tests/`). |
| Docker Swarm services | ⛔ ➕ | **Beyond nginx-proxy**: docker-gen only exposes *classic-swarm* node metadata (`container.Node`), never Swarm-mode services/tasks. Swarm-mode support would be a DockYarp extension → [`add-docker-swarm-support`](items/add-docker-swarm-support.md). |
| Remote daemon over TLS (`DOCKER_HOST`+`DOCKER_TLS_VERIFY`/`CERT_PATH`) | ✅ | `Docker:CertPath` (dir with `ca.pem`/`cert.pem`/`key.pem`) presents a client cert to a `tcp://` daemon; `Docker:TlsVerify` validates the daemon against `ca.pem` (custom root trust). The pinned Docker.DotNet has no `CertificateCredentials`, so a custom `Credentials` wires the cert + callback onto its `ManagedHandler`. Construction/verify unit-tested; live TLS connection runtime. |
| Event debounce (docker-gen `-wait`) | ✅ | A burst of Docker events coalesces into one reconcile: a quiet window (`Docker:ReconcileDebounceMin`, default 250 ms, extended per event) capped by `ReconcileDebounceMax` (2 s); `Min=0` disables it. Startup/reconnect passes stay immediate. Policy + coalescing loop unit-validated; live coalescing e2e-deferred (`add-reconcile-debounce`). |
| `RESOLVERS` (custom DNS) | 🚫 | .NET resolves DNS; not applicable. |
| Custom external ports (`HTTP_PORT`/`HTTPS_PORT`, per-vhost `EXTERNAL_HTTPS_PORT`) | ✅ | Global listeners = `Server:HttpPort`/`HttpsPort` (default 8080/8443); per-vhost `EXTERNAL_HTTPS_PORT` sets the HTTP→HTTPS redirect port. `EXTERNAL_HTTP_PORT` has no per-vhost target (the HTTP listener is global). |

## Ops & extensibility

| Feature | Status | Notes / item |
|---|---|---|
| Static configuration source (file) | ✅ | JSON variant, merged with precedence. |
| Custom error pages | ✅ | DockYarp-generated errors. |
| Access logging (structured + JSON + disable) | ✅ | `LOG_JSON`/`DISABLE_ACCESS_LOGS` covered. Every proxied request is logged whatever its path (only DockYarp's own scrape endpoint is excluded); `RemoteIp` writes IPv4 clients as plain IPv4. The default line starts with the client address; `RouteId`/`ClusterId`/`Destination` name the serving application; control characters are escaped as `\xNN` (no log forging). No query string in the default logs; credential-like parameters are masked in `Query`/`Referer` (nginx-proxy logs them as received). |
| Admin API (`/api/*`) + Prometheus `/metrics` | ✅ | |
| Graceful shutdown | ✅ | |
| `vhost.d`-style per-vhost/global config + route override | ✅ | Structured overrides: per-host/`default` response headers + static-route replacement (not raw nginx; request-headers/location = future structured additions). |
| `SERVER_TOKENS` (hide/adjust `Server`) | ✅ | Suppressed by default; global `Security:ServerHeader` for a custom value; per-host `SERVER_TOKENS=off` opts a host out. |
| `DEBUG_ENDPOINT`-style config dump | ✅ | Admin `GET /api/resolve?host=&path=` returns the effective route/transforms/TLS/security/cluster (API-key protected). |
| Custom `LOG_FORMAT` template | ✅ | `AccessLog:Fields` selects an ordered field set (structured analog of `LOG_FORMAT`). `Query`/`Referer` are masked, extensible with `AccessLog:MaskedQueryParameters`. |

## Non-goals (architectural — deliberately not ported)

- **fastcgi / uwsgi upstreams** — not HTTP; outside a YARP L7 reverse proxy.
- **TCP/UDP `stream {}` (L4) proxying** — YARP is L7.
- **Split docker-gen / nginx container mode** — DockYarp is a single .NET process; the split exists only to
  keep the Docker socket off nginx, which the socket-proxy already solves for us.
- **`RESOLVERS`** — DNS resolution is handled by .NET, not an nginx `resolver` directive.
- **Response buffering to disk** — YARP streams by default (a feature, not a gap).
- **acme-companion container side-effects** — `ACME_RESTART_CONTAINER` needs write access to the Docker API (the
  socket-proxy is read-only by design) and `ACME_PRE_HOOK`/`ACME_POST_HOOK` need a shell (the chiseled image has
  none). Certificates for hosts DockYarp does not route (`ACME_STANDALONE_CERTS`, `ACME_HOST` without
  `VIRTUAL_HOST`, used to feed certs to mail/FTPS containers) serve the same purpose and are left out with them;
  the PEM files in the certificate directory remain mountable by other containers.
