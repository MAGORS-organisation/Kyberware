# Security policy

## Supported versions

Kyberware is in its pre-release phase. Security fixes go into the newest release: the latest alpha or
release candidate until 1.0.0 ships, and the latest 1.x after that. Older pre-releases are not patched;
upgrade instead.

## Reporting a vulnerability

**Do not open a public issue, pull request or discussion for a security problem.**

Report it privately through GitHub's private vulnerability reporting:
<https://github.com/MAGORS-organisation/Kyberware/security/advisories/new>

Please include:

- the affected component (edge, control plane, CLI, Helm chart or Compose file, or one of
  the SDKs) and the version or commit;
- the configuration needed to reproduce it, if it differs from the shipped defaults;
- steps to reproduce, or a proof of concept, and the impact you expect;
- whether you want to be credited, and under which name.

We confirm receipt, keep you informed while we investigate, and agree a disclosure date with you
before anything is published. Fixes are released as a new version and described in a GitHub security
advisory and in [CHANGELOG.md](CHANGELOG.md).

## Scope

In scope: the code in this repository, the container images and the Helm chart built from it, the
CLI programs attached to each release, and the SDKs in `sdk/`.

Out of scope:

- findings that require a deployment to ignore the documented setup, for example running with
  `KYBERWARE_TLS=internal` on the internet, or publishing the database, Valkey or the metrics endpoint
  without authentication;
- denial of service by volume alone;
- vulnerabilities in third-party dependencies that do not affect Kyberware's use of them. Report those
  upstream;
- the warnings macOS and Windows show for the unsigned CLI programs (known; see
  [docs/cli.md](docs/cli.md#verify-the-download)).

## Verifying releases

The release workflow signs everything it publishes with Sigstore (keyless, through GitHub Actions).
Verify with cosign 3.0 or later; older versions do not read the bundle format by default.

- **Container images and the Helm chart** in GHCR: `cosign verify <reference>`, for example
  `cosign verify ghcr.io/magors-organisation/kyberware-edge:<version>` or
  `cosign verify ghcr.io/magors-organisation/charts/kyberware:<version>`.
- **Files attached to a release** (the CLI archives and their checksum list, the SBOMs, the CBOM and
  the chart): `cosign verify-blob --bundle <file>.sigstore.json <file>`.

Both need `--certificate-oidc-issuer https://token.actions.githubusercontent.com` and the identity of
the release workflow:

- for a known release, the exact identity of its tag:
  `--certificate-identity https://github.com/MAGORS-organisation/Kyberware/.github/workflows/release.yml@refs/tags/v<version>`;
- for any release, the regular expression
  `--certificate-identity-regexp '^https://github\.com/MAGORS-organisation/Kyberware/\.github/workflows/release\.yml@refs/tags/v'`.

[docs/cli.md](docs/cli.md#verify-the-download) walks through the checks of a CLI download. The CLI
programs bundle the .NET runtime, whose version the release notes name; a .NET security fix reaches
them through a new Kyberware release.

## Good faith

We will not pursue anyone who acts in good faith under this policy:

- test only against your own installation;
- do not access, change or delete other people's data;
- give us reasonable time to fix the problem before you disclose it.
