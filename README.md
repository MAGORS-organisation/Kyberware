# Kyberware

Kyberware is a self-hosted deep-linking and install-attribution service. It runs short links on your
own domain, sends each visitor to the right place (the app, the App Store or Google Play, or the web),
publishes the files iOS Universal Links and Android App Links need, and tells a freshly installed app
which link brought the user in (deferred deep linking).

It is meant for teams that want to own this infrastructure and their users' data: for example teams
that relied on Firebase Dynamic Links, which Google shut down in August 2025, or that do not want a
commercial attribution vendor in the path of every click.

> **Status: alpha (`1.0.0-a2-1`).** An early preview. CI builds it, runs its test suites and a Compose
> smoke test against the released images, but the API, the configuration and the behaviour may still
> change. The first release candidate will be `1.0.0-rc.1`. Read [Known limitations](#known-limitations)
> before you deploy it.

## How Kyberware works

A link in a campaign, an e-mail or a QR code has one job: take the person who opens it to the right
place. On a phone that is the app, opened on the screen the link promised, or the store when the app
is missing. After the install the app should still know which link brought the user in, so that the
user lands where the link promised and the campaign gets the credit. Kyberware does this on your own
domain, and every click and install stays in your own database.

1. **You create a link** with the `kyberware` CLI or through the API: a slug on your domain, the web
   target, the path inside the app, UTM parameters, an Open Graph preview, a validity window and
   routing rules (platform, country, language, channel, time window, A/B split). The store fallback is
   a rule too: `kyberware links create <url> --app <app>` turns the store URLs of a registered app into
   app-or-store rules.
   Links can also come from a template or a bulk import.
2. **Someone opens it.** On a phone with the app installed, the operating system usually opens the
   app directly through Universal Links or App Links, and the SDK reports the open. Otherwise the edge
   service decides from the request who is asking. A desktop browser is redirected. When the link has
   an app-or-store rule, a phone gets a short interstitial page with an "Open in the app" button and a
   store fallback, and links opened in the in-app browsers of Facebook, Instagram, TikTok and others
   always get it. A link with only a web target redirects phones as well. A recognised crawler gets a
   preview card. The edge records the click for analytics.
3. **The app is installed and opened for the first time.** The Kyberware SDK in the app asks which
   link brought this user in, and Kyberware matches the install to the click: through the Google Play
   install referrer on Android, a six-character claim code that the iOS interstitial shows and the user
   enters in the app, or a login hint the web SDK recorded. An optional probabilistic match on device
   signals is reported with its confidence. Matching runs only when the tenant is in consent mode
   `full` and the user gave attribution consent (see [Privacy](#privacy)).
4. **You see the result.** Clicks, installs, conversions and attribution quality appear in
   `kyberware stats` and `kyberware watch`, the analytics API exports them as CSV or Parquet, and signed webhooks (such as
   `attribution.created`) tell your own backend about each attribution.

## What it does

- **Short links on your domain** with a generated or custom slug, per-platform routing rules
  (redirect to the web, open the app or go to the store, store only, block), A/B variants, validity
  windows, UTM parameters, Open Graph previews, QR codes (SVG and PNG) and a version history.
- **Platform routing.** Desktop browsers are redirected. Under an app-or-store rule, iPhones and
  Android phones get an interstitial that opens the app or the right store. Social crawlers (Facebook, Slack and others)
  get a preview page. Search engines are kept out of the index.
- **App association files.** `/.well-known/apple-app-site-association` and
  `/.well-known/assetlinks.json` are generated from the apps you register.
- **Deferred deep linking.** After an install the app asks which link brought the user in:
  - **Android:** deterministic match through the Google Play install referrer.
  - **iOS:** deterministic match through a short claim code shown on the interstitial.
  - **Login:** a login hint the web SDK records before sign-up.
  - **Probabilistic:** an optional match on device signals, reported with its confidence and never
    as certain.

  Every one of these needs the tenant in consent mode `full` and the visitor's attribution consent
  (see [Privacy](#privacy)). With the default mode, `aggregate_only`, installs are counted but not
  matched to clicks.
- **Analytics.** Clicks, installs, conversions, attribution quality and breakdowns by country,
  platform, channel, campaign and more, stored in PostgreSQL. An experimental ClickHouse provider
  reads them from ClickHouse instead: the control plane writes SDK events there, and you copy the
  clicks over yourself (see [Known limitations](#known-limitations)).
- **Operations.**
  - Multi-tenancy (the CLI calls a tenant a *workspace*), API keys with roles and scopes (stored as
    Argon2id hashes), OIDC sign-in for the CLI, and SDK keys that can only call the ingestion routes.
  - Signed webhooks, a public abuse-report form, tenant data export and per-install erasure.
- **Command-line interface** `kyberware` for Windows, Linux and macOS: links, routing rules, domains,
  apps, analytics and administration over the REST API ([`docs/cli.md`](docs/cli.md)). English is the
  only supported language. Releases publish it as a self-contained program for Windows, Linux and macOS
  (x64 and Arm64) with SHA-256 checksums and Sigstore bundles.
- **SDKs** for the web ([`sdk/web`](sdk/web)), Android ([`sdk/android`](sdk/android)) and iOS
  ([`sdk/ios`](sdk/ios)), MIT-licensed so that they can ship inside closed-source apps.

## Architecture

```
                                internet
                                    │
                     Caddy (TLS, HTTP/1.1, 2 and 3)
                   ┌────────────────┴─────────────────────┐
         kyberware-edge ×N                        kyberware-control
         links, redirects, interstitials,         management API (/api/*),    
         previews, QR, .well-known files          SDK ingestion (/v1/*), webhooks,
         L1: in-process cache (HybridCache)       background jobs
                   └────────────────┬─────────────────────┘
       L2: Valkey  ·  L3: PostgreSQL 16+  ·  ClickHouse (optional)
```

Kyberware runs as two ASP.NET Core services on .NET 11 behind a reverse proxy.

- **`kyberware-edge`, the data plane,** answers every click: link resolution, redirects,
  interstitials, Open Graph previews, QR codes and the `.well-known` association files. It runs on
  the slim ASP.NET Core host (`CreateSlimBuilder`), reads PostgreSQL through plain Npgsql commands
  without Entity Framework Core, and puts click events in a queue instead of waiting for the
  database. Its load profile ([`tests/load`](tests/load)) targets a p95 under 25 ms and a p99
  under 50 ms at a steady 2,000 resolves per second. Run as many replicas as your traffic needs.
- **`kyberware-control`, the control plane,** holds everything else: the management API that the
  `kyberware` CLI talks to, SDK ingestion under `/v1/*` with deferred deep-link matching, webhooks, exports and
  erasure, and the background jobs (analytics rollups, retention, webhook delivery, domain
  verification, URL reputation checks and, when turned on, GeoIP database updates). It uses Entity
  Framework Core 11 on PostgreSQL. Several replicas can run side by side: each background
  job takes a PostgreSQL advisory lock per run, so only one replica runs it at a time.
- **Caddy** terminates TLS with automatic certificates and speaks HTTP/1.1, HTTP/2 and HTTP/3.
  `/api/`, `/v1/` and `/abuse-reports/` (each with everything below it) and
  `/.well-known/jwks.json` go to the control plane; everything else on the link domain goes to the
  edge. `/metrics` is not published.

Both services run as a non-root user, and the shipped Compose file and chart give them a read-only
root filesystem.

## Data storage in three tiers (L1, L2, L3)

Every click waits for one answer: where does this link go? If the database answered every time, it
would set the speed of every campaign, and its outage would be an outage of every link. Kyberware
therefore keeps that answer in three tiers, from the fastest to the most durable, and asks a slower
tier only when the faster one does not know. This is the hybrid caching model of .NET 11
(`Microsoft.Extensions.Caching.Hybrid`) with Valkey as the shared tier and PostgreSQL as the source
of truth.

| Tier | Technology | Where the data lives | Shared by | A link stays | Its job |
|---|---|---|---|---|---|
| **L1** | HybridCache, in-process memory (.NET 11) | RAM of each edge replica | that replica only | up to 30 s | answers most link lookups without a network hop |
| **L2** | Valkey (Redis protocol) | RAM of the Valkey server | every edge and control replica | up to 10 min | answers a new or restarted replica in one round trip and keeps the load off PostgreSQL |
| **L3** | PostgreSQL 16 or newer (the shipped stack runs 18) | disk | everything | until it is changed | the source of truth: every change is written here first |

The lifetimes are the defaults of `Kyberware:Edge:Cache` (`L1Seconds`, `L2Minutes`,
`NegativeSeconds`). The release load test reports how many resolves of existing links L1 and L2
answer, against a target of 95 %.

### Reading a link

```
  click on go.example.com/summer
      │
      ▼
  L1  memory of this edge replica ────────── hit ───────────▶ answer
      │ miss
      ▼
  L2  Valkey, shared by all replicas ─────── hit ───────────▶ keep in L1, answer
      │ miss
      ▼
  L3  PostgreSQL, one SQL query ────────────────────────────▶ keep in L2 and L1, answer

  answer: a redirect, an interstitial or a preview for the visitor
  click:  queued in memory, written to PostgreSQL in a batch
```

- **One key per link.** The edge caches each link as one snapshot, `lnk:{host}:{slug}`, that already
  holds its routing rules, the tenant's consent mode and the store URLs of its apps. A full miss of a
  link is one SQL query, which runs on a read replica when you configure
  `ConnectionStrings:PostgresRead`. Interstitial and preview pages also need the domain's branding,
  which has its own cache entry (`dom:{host}`).
- **Unknown slugs are cached too,** as a miss for 15 seconds, so a burst of requests for a link that
  does not exist does not reach the database each time. A network (`/24` for IPv4, `/48` for IPv6)
  that keeps asking for unknown slugs gets a `429` once its budget of misses is spent, and then only
  `404` answers, for existing links too, for 15 minutes.
- **The `.well-known` files** are cached for 15 minutes in L1 and L2, and served with the same
  `max-age`.

### Keeping the tiers current

A change made with the CLI or through the API is written to PostgreSQL first. The control plane
then removes the affected entries from Valkey and publishes an invalidation on the Valkey channel
`kyberware:cache:invalidation`. Every edge replica listens on that channel and drops the same entries
from its own L1, so the next click reads the new version.

That message is best effort, and the lifetimes are the safety net. If an edge replica misses it, the
replica serves the old version of a link for at most 30 seconds (`L1Seconds`). Without Valkey there
is no message at all, and each replica picks up a changed link when its L1 entry expires, again
within 30 seconds by default. The `.well-known` files and a domain's settings can stay cached for up
to 15 minutes.

### Writing clicks

Clicks do not pass through the cache tiers. The edge records each click in an in-memory queue of up
to 100,000 events and answers the visitor at once. A background writer moves the queue into
PostgreSQL with `COPY`, in batches of up to 5,000 rows or every 250 ms, into the daily partitions of
`click_events`. The visitor never waits for analytics. The price is that click events are lost when
the queue is full or when a batch cannot be written. The metric `kyberware.click_events.dropped`
counts the events refused by a full queue, and `kyberware.event_batch.failures` counts the batches
that could not be written. The SDK events from apps (installs, opens, conversions) are different: the control
plane writes them before it answers.

### When a tier is down

| Unavailable | What still works | What does not |
|---|---|---|
| **Valkey** | The edge resolves links from L1 and PostgreSQL. Rate limits fall back to a counter in each replica. | Replicas no longer share rate limits or receive invalidations, so a changed link reaches each replica when its L1 entry expires (30 s; up to 15 min for the `.well-known` files). |
| **PostgreSQL** | Links still held in L1 or L2 keep resolving until their entries expire (30 s in L1, 10 min in L2). | A link that is not cached answers `503`. Click events of that period are lost. The control plane answers `503` to everything that needs the database, so the CLI can neither show nor change data and the SDK endpoints fail too. |

## Solution layout

```
Kyberware.sln
├── src/
│   ├── Kyberware.Domain                 shared kernel: entities, routing engine, consent gate, ports; no dependencies
│   ├── Kyberware.Crypto                 key derivation, slug permutation, click ids, Argon2id key hashing, signing
│   ├── Kyberware.Persistence            EF Core 11 model, migrations and repositories of the control plane
│   ├── Kyberware.Persistence.Fast       the hot path: plain Npgsql reads, COPY writers, HybridCache with Valkey
│   ├── Kyberware.Analytics.Postgres     analytics store: partitions, rollups, retention, CSV and Parquet export
│   ├── Kyberware.Analytics.ClickHouse   experimental ClickHouse analytics provider
│   ├── Kyberware.Edge                   the edge service (data plane)
│   ├── Kyberware.Control                the control service (control plane)
│   └── Kyberware.Cli                    the kyberware command-line interface
├── tests/
│   ├── Kyberware.UnitTests              routing, consent, slugs and crypto, with CsCheck property tests
│   ├── Kyberware.ContractTests          OpenAPI, problem-type and webhook-schema contracts
│   ├── Kyberware.SecurityTests          open redirects, SSRF, tampering, enumeration, cross-tenant access
│   ├── Kyberware.IntegrationTests       end to end against PostgreSQL 18 and Valkey 8 (Testcontainers)
│   ├── Kyberware.Cli.Tests              CLI commands, output formats and exit codes
│   ├── Kyberware.FuzzDriver             SharpFuzz driver for the security fuzz targets, run by hand
│   └── load/                            k6 resolve profile
├── deploy/
│   ├── docker/                          Dockerfiles: edge, control, PostgreSQL with pg_partman
│   ├── docker-compose.yml               the one-server stack behind Caddy
│   ├── helm/kyberware/                  the Kubernetes chart
│   └── aspire/Kyberware.AppHost         a local .NET Aspire app host
└── sdk/
    ├── web/                             @kyberware/web
    ├── android/                         net.kyberware:kyberware-sdk
    └── ios/                             Swift package KyberwareSDK
```

The project references point one way. `Kyberware.Domain` depends on nothing. The edge references only
`Domain`, `Crypto` and `Persistence.Fast`, so Entity Framework Core never loads on the hot path. The
control plane references every library. The CLI references only `Domain`, for the API contracts it
shares with the server. The three SDKs build with their own tools (npm, Gradle, SwiftPM) and are not
part of `Kyberware.sln`.

## Quick start (local)

Requirements: Docker with Compose v2, and the Kyberware CLI: a release download
([docs/cli.md](docs/cli.md#install)), or the .NET SDK 11 to run it from source. The .NET SDK is also
needed to build the server from source without Docker.

```sh
cd deploy
./setup-dev.sh --build
```

On Windows, run `.\setup-dev.ps1 -Build` in PowerShell instead. The script:
- writes `deploy/.env` with generated secrets, `KYBERWARE_DOMAIN=localhost` and `KYBERWARE_TLS=internal`;
- builds the two images from source;
- starts the stack with the development overlay, which also publishes the services on `127.0.0.1`.

When it is up:

| What | Where |
|---|---|
| Control plane API, for the CLI | <http://localhost:8081/> |
| API reference (Development only) | <http://localhost:8081/scalar/v1> |
| Links and `.well-known` files | <http://localhost:8080/> (edge), or <https://localhost/> through Caddy |

**Install the CLI** from the release page ([docs/cli.md](docs/cli.md#install)), or run it from
source: type `dotnet run --project src/Kyberware.Cli --` wherever this guide says `kyberware`.

**First sign-in.** On an empty database the control plane creates the tenant `default` with the
owner key that `deploy/.env` holds as `KYBERWARE_BOOTSTRAP_INITIAL_API_KEY`. It never prints or logs
that key.
1. Sign in with the CLI: `kyberware login --server http://localhost:8081`, and paste that key when
   asked.
2. Create a named owner key: `kyberware keys create --name <your name> --role owner`.
3. Sign in with the new key and revoke the first one: `kyberware keys revoke root-bootstrap`.

Then `kyberware setup` walks through steps 1–3. Or run them as commands:

1. **Domains:** add the host your links live on: `kyberware domains add <host>`.
2. **Apps:** register your iOS app (Team ID and bundle ID) and Android app (package name and the
   SHA-256 fingerprint of the signing certificate):
   `kyberware apps add ios <bundle-id> --team-id <team-id>` and
   `kyberware apps add android <package> --fingerprint <sha256>`. Issue an SDK key for each with
   `kyberware apps sdk-keys create ios:<bundle-id>` (the prefix is needed when the bundle id is
   registered on both platforms).
3. **Links:** create a link with a web target and the app's store URLs, and open it:
   `kyberware links create <url> --app <bundle-id>`.
4. **Deferred deep linking:** set the workspace's consent mode to `full` with
   `kyberware workspace edit --consent-mode full`. The server lets only the instance operator change a
   workspace today (there is no own-workspace update in the API yet): the owners of the workspace that
   `KYBERWARE_INSTANCE_TENANT_ID` names, otherwise, as in a standard install, the owners of the
   bootstrap workspace `default`, the one you signed in with
   ([docs/cli.md](docs/cli.md#instance-operator) gives the whole rule). On a server with several
   workspaces the operator runs `kyberware workspaces edit <workspace> --consent-mode full`.
   `KYBERWARE_CONSENT_MODE=full`, set before the first start, makes `full` the default for the
   bootstrap workspace and for workspaces created without a mode; set later, it changes no existing
   workspace.

## Running it for real

Apple and Google fetch the association files only over HTTPS with a publicly trusted certificate.
Universal Links and App Links therefore work only on a real domain, not with `KYBERWARE_TLS=internal`.

### Docker Compose (one server)

```sh
cd deploy
cp .env.example .env
```

Fill in every value of `.env` marked REQUIRED, then start the stack:

```sh
docker compose up -d
```

- **Domain and TLS:** set `KYBERWARE_DOMAIN` to your link domain and `KYBERWARE_TLS` to an e-mail
  address, so that Caddy obtains a certificate through ACME.
- **Secrets:** `.env.example` explains every variable. Generate the secrets as it shows, and keep
  `KYBERWARE_MASTER_SECRET` with your database backups, because the slug permutation derives from it.
- **First owner key:** set `KYBERWARE_BOOTSTRAP_INITIAL_API_KEY` before the first start, generated
  with the command `.env.example` gives. Compose starts without it, but then the database gets no
  tenant and nobody can sign in. Sign in with it and rotate it as described under
  [Quick start](#quick-start-local).
- **Images:** they are published to `ghcr.io/magors-organisation/kyberware-{edge,control}` by the
  release workflow. Until the version you want is there, run `docker compose build` to build them from
  source.
- **PostgreSQL image:** the Compose file's `postgres` service needs PostgreSQL 18 or newer
  (`POSTGRES_IMAGE`). Kyberware itself runs on 16 and 17 too, but only as an external database: the
  Compose file mounts its data volume where 18 keeps its data, so a 16 or 17 image there loses its
  data on `docker compose down`.

### Kubernetes (Helm)

The chart is in [`deploy/helm/kyberware`](deploy/helm/kyberware); `values.yaml` documents every
setting. The release workflow publishes it as `oci://ghcr.io/magors-organisation/charts/kyberware`.

Put the connection strings in a values file rather than on the command line: Helm's `--set` splits
values at commas, and a Valkey connection string contains one.

```yaml
# my-values.yaml
ingress:
  host: go.example.com
externalPostgres:
  connectionString: "Host=pg.example.internal;Database=kyberware;Username=kyberware;Password=…"
externalValkey:
  connectionString: "valkey.example.internal:6379,password=…"
networkPolicy:
  # The chart's NetworkPolicies allow egress only to the data stores named here.
  postgres:
    cidrs: ["10.20.0.0/24"]
  valkey:
    cidrs: ["10.20.1.0/24"]
```

```sh
owner_key="kyberware_$(LC_ALL=C tr -dc A-Za-z0-9 </dev/urandom | head -c 8)_$(LC_ALL=C tr -dc A-Za-z0-9 </dev/urandom | head -c 43)"
helm install kyberware oci://ghcr.io/magors-organisation/charts/kyberware --version 1.0.0-a2-1 \
  -f my-values.yaml \
  --set secrets.masterSecret="$(openssl rand -base64 48)" \
  --set secrets.edgeSecret="$(openssl rand -base64 48)" \
  --set secrets.bootstrapOwnerKey="$owner_key"
```

- **Network policies:** they are on by default. Name your PostgreSQL and Valkey under
  `networkPolicy.postgres` and `networkPolicy.valkey` (as CIDRs, or with namespace and pod
  selectors). Otherwise the migration job and the services cannot reach them.
- **First owner key:** `secrets.bootstrapOwnerKey` is what you sign in to the CLI with (`kyberware login`), exactly as
  with Compose. The chart's install notes repeat the next steps.
- **Production profile:** `values-production.yaml` takes its secrets from an existing Secret.
- **Evaluation install:** `postgresql.enabled=true` and `valkey.enabled=true` bring bundled databases.

## Integrating the SDKs

| Platform | Package | Guide |
|---|---|---|
| Web | `@kyberware/web` (ESM, CJS and a script-tag build) | [sdk/web/README.md](sdk/web/README.md) |
| Android | `net.kyberware:kyberware-sdk` (Android 6.0+, API 23) | [sdk/android/README.md](sdk/android/README.md) |
| iOS | Swift package `KyberwareSDK` (iOS 15+) | [sdk/ios/README.md](sdk/ios/README.md) |

Every SDK sends its SDK key as a bearer token to the control plane's `/v1/*` routes. SDK keys are
publishable: they can only report installs, opens and events, never change configuration.

The SDK's `endpoint` is the host that routes `/v1/*` to the control plane. With the Compose file and
the chart's default values that is your link domain. With `values-production.yaml` it is
`ingress.controlHost`.

## API

The management API is described by the OpenAPI document
[`src/Kyberware.Control/openapi/kyberware-control.json`](src/Kyberware.Control/openapi/kyberware-control.json).
The control service also serves it at `/openapi/v1.json`, with a reference UI at `/scalar/v1`:
- **When:** in Development, or in production when `Kyberware:Control:ExposeApiDocs` is `true`.
- **Where:** the link host does not route these paths: the shipped Caddyfile's `@control` matcher and
  the chart's default `ingress.controlPaths` leave them out on purpose. A separate control host sends
  every path to the control service, so they are reachable there: `ingress.controlHost` (set in
  `values-production.yaml`) or the commented `control.example.com` block in the Caddyfile. Otherwise
  reach the control service directly (port 8081), or add both `/scalar` and `/openapi` to the link
  host's control routes.

- **Authentication:** `Authorization: Bearer kyberware_…` with an API key.
- **Errors:** RFC 9457 problem documents whose `type` is a stable identifier under
  `https://kyberware.net/problems/`.
- **Retries:** the writes on links, link templates, domains, apps, tenants and keys accept an
  `Idempotency-Key` header. A retried request is then answered from the first attempt instead of
  running twice.
  - Requests that issue an API key or an SDK key are the exception: a retry gets a `409`
    (`reason: one_time_secret`) with the issued key's ID, because the secret is shown only once and is
    never stored.
  - Creating a webhook does not take an `Idempotency-Key`.

## Privacy

- **Consent mode per tenant:**
  - `off`: no per-click data is stored;
  - `aggregate_only` (the default): counts only, and no install is matched to a click;
  - `full`: clicks can be matched to installs, but only for a visitor who gave attribution consent.

  In `full` mode the interstitial asks the visitor for that consent. A consent tool can also pass
  the visitor's choice on the link as `dl_consent`. Set it with
  `kyberware workspace edit --consent-mode <mode>` (instance operator only today).
- **IP addresses:** `KYBERWARE_IP_STORAGE` caps what may be derived from a client address (`none`,
  `hash_only` (the default), `prefix` or `full`).
- **What the SDKs send without consent:**
  - Every event other than `link_open` (first opens, sessions, conversions, custom events) is
    dropped until the user grants analytics consent. That is the default, and the mobile SDKs let
    you change it.
  - A resolve without attribution consent is answered without a match.
  - Device signals for probabilistic matching are sent only with attribution consent.
  - The Android and iOS SDKs report a `link_open` when the app is opened through one of your links,
    whatever the consent state. It is treated as a first-party measurement of your own link, and the
    server records it as a direct open.
- **Data subject requests:** `kyberware privacy erase <install-id>` and the API erase the installs,
  the attributions and the SDK events stored in PostgreSQL for one `install_id`. Two copies of it
  stay: the payloads of `attribution.created` webhook deliveries (and what your endpoints received),
  and, with the ClickHouse analytics provider, the SDK events in ClickHouse. `kyberware export` (the
  API's `GET /api/v1/exports/tenant`) downloads a ZIP of the workspace's records: the workspace,
  domains, apps, campaigns, links, webhooks, API keys, installs, attributions, abuse reports and the
  audit log. It leaves out click events, SDK events, webhook deliveries and the domain check history;
  `kyberware stats export` exports the analytics.

The operator is the data controller; check these settings against your own legal basis.

## Known limitations

- **Alpha:** an early pre-release, so the API and the configuration may still change before 1.0.0.
  It builds on the final releases of .NET 11, Entity Framework Core 11 and Npgsql 11, the PostgreSQL
  driver and its Entity Framework Core provider.
- **CLI binaries:** the programs attached to each release are not code-signed, so macOS Gatekeeper
  and Windows SmartScreen may block or warn at their first start. Verify the download and start it
  as [docs/cli.md](docs/cli.md#verify-the-download) describes.
- **Own workspace:** its name and consent mode are changed only by the instance operator, because the
  API has no `PATCH /api/v1/tenants/me` yet. `KYBERWARE_ALLOW_TENANT_SELF_SERVICE=true` does not make
  every owner one: it lets the owners of the server's only workspace operate it when neither
  `KYBERWARE_INSTANCE_TENANT_ID` nor the bootstrap workspace names an operator, and it keeps the server
  to that one workspace ([docs/cli.md](docs/cli.md#instance-operator)).
- **SDK distribution:** the SDKs are not yet on npm, Maven Central or CocoaPods. Build them from
  this repository as each guide describes; the iOS package resolves directly from it.
- **GeoIP:** country-based rules and breakdowns need a MaxMind GeoLite2 or GeoIP2 database that you
  provide (`KYBERWARE_GEOIP_PATH`). Without one, countries are unknown and geographic rules fall
  through to the default rule.
- **App version rules:** a routing rule's `app_version` condition matches only a request the app
  itself made: a direct open that the Android or iOS SDK resolves (`POST /v1/resolve-link`), or a
  request to the link whose `User-Agent` carries `KyberwareSdk/<app version>`, for example from a
  webview the app controls. A click in a browser or an in-app browser carries no app version, so such
  a rule never matches it and the click falls through to the next rule. The `min_app_version` of a
  registered app is stored and exported, but nothing acts on it.
- **Topology:** one region and one PostgreSQL primary. Both services scale horizontally. Replicas
  share most rate limits through Valkey; without it, or while it is unreachable, each replica counts
  on its own. The abuse-report limit and the limit on concurrent bulk imports are always counted per
  replica. Each background job takes a PostgreSQL advisory lock per run, so one replica runs it at a
  time.
- **Database outages:** see [When a tier is down](#when-a-tier-is-down). Cached links keep resolving
  only until their cache entries expire, and click events of the outage are lost.
- **iOS deferred deep linking:** deterministic only through a claim code, or a login hint the web SDK
  recorded. iOS offers no install referrer, and probabilistic matching is opt-in and requires consent.
- **ClickHouse:** the ClickHouse analytics provider is experimental. Clicks are always written to
  PostgreSQL, and copying them into ClickHouse is up to you. With this provider selected, the control
  plane writes SDK events (installs, opens, conversions) to ClickHouse instead of PostgreSQL.
- **SDK rate limits:** `/v1/resolve` and `/v1/events` are limited per `install_id` and also per tenant
  and caller network (`/24` or `/48`): by default 600 resolves and 6,000 events a minute.
  - The network limits apply only when the control plane sees the client's public address, so
    configure the proxy's forwarded headers as the shipped Compose file and chart do.
  - If your backend relays SDK calls instead of the apps calling Kyberware directly, all of them
    arrive from one address and share one budget. Raise or switch off
    `Kyberware:RateLimits:ResolvePerNetworkPerMinute` and `Kyberware:RateLimits:EventsPerNetworkPerMinute`
    (`0` = off), for example as `Kyberware__RateLimits__ResolvePerNetworkPerMinute` in the control
    plane's environment.

## Building and testing from source

```sh
dotnet build Kyberware.sln -c Release
dotnet run --project tests/Kyberware.UnitTests -c Release
dotnet run --project tests/Kyberware.ContractTests -c Release
dotnet run --project tests/Kyberware.SecurityTests -c Release
dotnet run --project tests/Kyberware.Cli.Tests -c Release
dotnet run --project tests/Kyberware.IntegrationTests -c Release
```

- **Integration tests** need Docker (Testcontainers).
- **CLI:** `dotnet run --project src/Kyberware.Cli -- --help`. Releases publish self-contained
  single-file programs for Windows, Linux and macOS on x64 and Arm64 ([`docs/cli.md`](docs/cli.md));
  `python .github/scripts/cli-package.py package --rid <rid>` builds the archive the same way as a
  release (Python 3.12, .NET SDK 11).
- **CI:** the workflows in [`.github/workflows`](.github/workflows) are the reference for every other
  check.

## Contributing and security

See [CONTRIBUTING.md](CONTRIBUTING.md). Report vulnerabilities privately as described in
[SECURITY.md](SECURITY.md), not in public issues. Changes between versions are listed in
[CHANGELOG.md](CHANGELOG.md).

## Licence

- **The engine** (everything except the SDKs) is licensed under the
  [GNU Affero General Public License v3.0 only](LICENSE). If you run a modified version as a network
  service, you must offer its source to the service's users.
- **The SDKs** in `sdk/` and the root `Package.swift` are MIT-licensed, so they can be embedded in
  any application.

See [NOTICE](NOTICE).
