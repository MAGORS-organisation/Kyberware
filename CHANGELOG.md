# Changelog

All notable changes to Kyberware are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## Versioning

Kyberware uses `MAJOR.MINOR.PATCH` with phpBB-style pre-releases:

`X.Y.Z-aN` (Alpha) → `X.Y.Z-bN` (Beta) → `X.Y.Z-RCN` (Release Candidate) → `X.Y.Z` (stable)

- `N` starts at 1 and goes up to 9 per stage (`-a1` … `-a9`). Above 9, package managers sort `a10` before `a2`.
- Labels as in phpBB: `a` and `b` in lowercase, `RC` in capitals: `1.0.0-a1`, `1.0.0-b1`, `1.0.0-RC1`. Never `-rc1`, `-A1` or `-B1`.
- Known cost: npm and strict SemVer compare labels in ASCII order, so they sort `1.0.0-RC1` before `1.0.0-a1`. NuGet ignores case and sorts correctly. In `sdk/web`, refer to a pre-release by exact version or dist-tag, never by a range.
- Text for people writes `Alpha N`, `Beta N` and `RC N`: `1.0.0 Beta 2`, `1.0.0 RC 1`. Write `RC` in capitals. Never write `rc` or `Release Candidate N` in text.
- An in-progress build carries the next pre-release plus `-dev` (for example `1.0.0-a2-dev`). `-dev` versions are never released, tagged or listed here.
- Each release gets its own section: `## [X.Y.Z-aN] - YYYY-MM-DD`. Move the entries from `[Unreleased]` into it on release day.
- This file is the technical source of truth. The customer-facing release notes come from this file.

## [Unreleased]

### Added

### Changed

- The coded default of `Kyberware:Webhooks:MaxAttempts` is now `8`, the value the shipped
  `appsettings.json` of `kyberware-control` already sets. Deployments that use the shipped
  configuration see no change.

### Fixed

- The `link.quarantined`, `link.released`, and `domain.verification_failed` webhooks are now
  written in the same database transaction as the state change. Before, the change was committed
  first, so a failure before the webhook was written left the tenant without notice.

### Removed

### Security

- `/v1/resolve` no longer stores the install referrer when the consent mode override of the
  clicked link's custom domain forbids click-to-install matching. Before, the referrer stayed on
  the installation record after the match was refused. A call for an installation that already
  has an attribution no longer stores the referrer of that call.
- `/v1/login-hints` no longer stores a login hint for a click that is not yet recorded when the
  request has no `url` and a custom domain of the tenant has a stricter consent mode override.
  The response is `accepted: false`. Tenants without such a domain see no change.

## [1.0.0-a1] - 2026-12-18

### Added

- **Edge node (`kyberware-edge`, AGPL-3.0-only):** slim ASP.NET Core host on .NET 11 serving short
  links, platform routing rules (web redirect, app-or-store, store-only, block, A/B split, time
  window, country, language, channel, app version), English interstitials, Open Graph previews,
  SVG/PNG QR codes, and `/.well-known/apple-app-site-association` plus `assetlinks.json` (including
  Android Dynamic App Links rules excluding reserved Kyberware paths). L1 in-process HybridCache
  (30 s), L2 Valkey (10 min) with `tenant:{id}` invalidation tags and distributed-read metrics, L3
  plain Npgsql against PostgreSQL 16+ (default image PostgreSQL 19), and non-blocking batched
  `COPY` click-event ingestion.
- **Control plane (`kyberware-control`, AGPL-3.0-only):** multi-tenant management REST API
  (`/api/v1/*`, OpenAPI document + Scalar reference), Argon2id-hashed API keys (`kyberware_*`) with
  roles and scopes, restricted SDK keys (`kybsdk_*`) for `/v1/*` ingestion only, signed `kybt`
  click/claim tokens, idempotent writes (`Idempotency-Key`), signed webhooks with SSRF-guarded
  HTTPS dispatch and background retries, abuse reports, tenant data export, per-install privacy
  erasure (including scrubbing `install_id` from `webhook_deliveries`), analytics rollups/retention
  with CSV and Parquet export, optional read-only ClickHouse analytics query provider (`FINAL` on
  `ReplacingMergeTree`), and PostgreSQL advisory-locked background workers.
- **CLI client (`kyberware`, AGPL-3.0-only):** English cross-platform command-line tool covering
  the full `/api/v1` surface (`login` with API key or OIDC SSO, OS keyring/file credentials,
  `setup`, `status`, `links` with rules/templates/import/QR/simulator, `domains`, `apps`,
  `sdk-keys`, `keys`, `webhooks`, `stats`, live `watch` panel, `abuse`, `privacy`, `workspaces`,
  `export`, and `completion` for PowerShell, bash, zsh, and fish). Releases publish self-contained
  single-file binaries for Windows, Linux, and macOS (x64 and Arm64) with SHA-256 checksums and
  Sigstore bundles.
- **Client SDKs (MIT):**
  - Web SDK (`sdk/web`, `@kyberware/web`): ESM, CJS, and IIFE script-tag build (9.85 kB gzip).
  - Android SDK (`sdk/android`, `net.kyberware:kyberware-sdk`, API 23+) with Play Install Referrer
    support and optional `linkHosts` App Links validation.
  - iOS SDK (`sdk/ios`, SwiftPM `KyberwareSDK`, iOS 15+) with claim-code and login-hint deferred
    deep linking and persisted consent state.
- **Deployment and supply chain:** Docker Compose stack behind Caddy (PostgreSQL 19, Valkey 8,
  non-root containers, read-only root filesystems, `DOTNET_EnableDiagnostics=0`), Kubernetes Helm
  chart (`deploy/helm/kyberware`) with NetworkPolicies, `.helmignore`, and optional Bitnami
  subcharts for evaluation installs (PostgreSQL 18 and Valkey 9, pinned by image digest; Bitnami
  publishes no PostgreSQL 19), .NET Aspire local app host (`deploy/aspire/Kyberware.AppHost`),
  multi-arch (`linux/amd64`, `linux/arm64`) cosign-signed container images, CycloneDX SBOMs, CBOM,
  Dependabot configuration, CodeQL, Trivy, OWASP ZAP baseline gates, and a fork-safe GitHub Actions
  `CLA` gate (`CLA.md` for MAGØRS, organisation.).
- **Internal documentation:** `docs/arch.md`, `docs/clickhouse-sync.md`, `docs/glossary.md`, and
  `RELEASE_NOTES_TEMPLATE.md`.

[Unreleased]: https://github.com/MAGORS-organisation/Kyberware/compare/v1.0.0-a1...HEAD
[1.0.0-a1]: https://github.com/MAGORS-organisation/Kyberware/releases/tag/v1.0.0-a1
