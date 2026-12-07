# Changelog

All notable changes to Kyberware are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). Alpha releases (`-aN`), their trial
builds (`-aN-M`) and release candidates (`-rc.N`) may still change the API and the configuration.

## [1.0.0-a1-2] - 2026-12-07

### Changed

- In the classic Windows console (conhost) the CLI draws its charts only with characters that the
  console's default font, Consolas, has: sparklines of three heights and bars in halves of a cell.
  The font lacks the other block characters, which showed as boxes. Windows Terminal and other
  terminals keep sparklines of eight heights and bars in eighths of a cell.

## [1.0.0-a1-1] - 2026-12-07

A trial build of the first alpha. Kyberware is now operated from the terminal, and English is its
only language.

### Added

- **Command-line interface `kyberware`** for Windows, Linux and macOS, a client of the control
  plane's REST API:
  - sign-in with an API key or single sign-on (OIDC in the browser, by pasting the address, or with
    a device code); named profiles; credentials in the operating system's credential store or an
    owner-only file;
  - `status` and `setup`; `links` with routing rules edited as YAML, templates, QR codes, bulk
    import and the routing simulator (`links test`); `domains` with DNS ownership checks; `apps` and
    their SDK keys; `keys`;
  - `webhooks` and their deliveries; `stats` (summary, breakdown, funnel, attribution quality, CSV
    and Parquet export); the live `watch` panel; `abuse` reports and the instance operator's
    decisions and quarantine; `workspace` and `workspaces`; `privacy erase`; `export`;
  - tables, JSON, YAML or CSV output (CSV text cells are neutralized against spreadsheet formulas),
    stable exit codes, completion for PowerShell, bash, zsh and fish. Guide:
    [docs/cli.md](docs/cli.md).
- **CLI downloads** on every release: self-contained single-file programs for Windows, Linux and
  macOS on x64 and Arm64, a SHA-256 checksum list and a Sigstore bundle for every file.

### Changed

- **Release checks**: the release also checks the Dockerfiles, `values-production.yaml`, the SDKs'
  version files and READMEs, the README's chart version, `docs/cli.md` and this changelog for the
  release's version; pull requests check that they agree.

### Removed

- **The web admin console** at `/admin/`; the `kyberware` CLI replaces it. Gone with it: the
  console's hosting in the control plane, with the settings `Kyberware:Control:ServeAdminSpa`,
  `Kyberware:Control:SpaIndexFile` (also set by the image, the Compose file and the chart) and
  `Kyberware:Control:AdminCorsOrigins` (no other origin can be allowed to call the management API
  from a browser); the `/admin` route in the Caddyfile and in the chart's `ingress.controlPaths`;
  the Node.js stage of the control-plane image; and the console's SBOM among the release assets.
  The slug `admin` stays reserved.
- **Slovak.** The edge's pages and the routing simulator's trace are in English only;
  `Accept-Language` no longer chooses their language (the edge setting
  `Kyberware:Edge:Interstitial:DefaultLanguage` is gone).
- **`default_language` of domains**, from the domain API and the OpenAPI document. A request that
  still sends it is not rejected; the field is ignored.
- **Web SDK:** the smart banner is English only; the `language` option, the `Language` and
  `LocalizedText` types, `resolveLanguage` and the `data-language` attribute are removed.
  `BANNER_STRINGS` holds the English strings, and `tagline` takes a string.

### Fixed

- **Routing simulator:** the trace checks every rule with the routing engine's own check, so it
  names the field the engine stopped on and can no longer contradict the decision. Before, rule
  values with surrounding spaces and rule languages with a region, such as `en-GB`, could be
  explained differently from how the edge routed the click.

## [1.0.0-a1] - 2026-11-30

The first public alpha.

### Added

- **Edge service.**
  - Resolves short links on your own domains and routes each visitor by platform: redirect,
    app-or-store interstitial, store, or block.
  - Supports A/B variants, validity windows and UTM parameters.
  - Serves Open Graph previews for social crawlers and QR codes in SVG and PNG.
  - Generates `apple-app-site-association` and `assetlinks.json` from the registered apps.
- **Control plane.** The management API for tenants, API keys and their roles and scopes, domains
  and their verification, apps, SDK keys, links, link templates, routing simulation, webhooks, abuse
  reports, tenant export and per-install erasure.
- **Deferred deep linking.**
  - Matching through the Google Play install referrer, iOS claim codes, login hints and, optionally,
    probabilistic signals, with replay protection on every deterministic method.
  - It needs consent mode `full` and the visitor's attribution consent.
- **Analytics.**
  - Clicks, installs, conversions, attribution quality and breakdowns, stored in PostgreSQL.
  - An experimental ClickHouse provider. With it selected, the control plane writes SDK events
    (installs, opens, conversions) to ClickHouse instead of PostgreSQL; clicks stay in PostgreSQL.
- **Admin console** at `/admin/`, in English and Slovak, with API-key or OIDC sign-in.
- **SDKs.** Web (`@kyberware/web`), Android (`net.kyberware:kyberware-sdk`) and iOS (`KyberwareSDK`),
  all MIT-licensed.
- **Deployment.**
  - A Docker Compose stack behind Caddy, with automatic TLS.
  - A Helm chart with external or bundled PostgreSQL and Valkey.
  - Signed container images with SBOM and provenance attestations.

### Security

- **Credential secrets and retries.** The secret of a new API key or SDK key is shown once and
  stored nowhere in plain text, the idempotency store included.
  - The store keeps only the issued key's `id` and `prefix`.
  - A retry with the same `Idempotency-Key` is answered with `409` (`idempotency-conflict`,
    `reason: one_time_secret`) naming the issued key, instead of returning the secret a second time.
- **Per-network limits on the SDK endpoints.** `POST /v1/resolve` and `POST /v1/events` are limited
  per installation, and also per tenant and caller network (`/24` or `/48`). The network limit stops
  a client that sends a new `install_id` with every call.
  - Settings: `Kyberware:RateLimits:ResolvePerNetworkPerMinute` (default 600) and
    `Kyberware:RateLimits:EventsPerNetworkPerMinute` (default 6000); `0` switches a limit off.
  - The network limits apply only to public client addresses, so the control plane must see them
    through the proxy's forwarded headers, as the shipped Compose file and chart configure.
  - A backend that relays SDK calls from one address shares one budget across all its users. Such a
    setup has to raise or switch off these limits.

[Unreleased]: https://github.com/MAGORS-organisation/Kyberware/compare/v1.0.0-a1-2...HEAD
[1.0.0-a1-2]: https://github.com/MAGORS-organisation/Kyberware/releases/tag/v1.0.0-a1-2
[1.0.0-a1-1]: https://github.com/MAGORS-organisation/Kyberware/releases/tag/v1.0.0-a1-1
[1.0.0-a1]: https://github.com/MAGORS-organisation/Kyberware/releases/tag/v1.0.0-a1
