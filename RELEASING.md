# Releasing scenario-proto

A release is a strict `x.y.z` tag on `main` (for example `0.1.0`, with no
`v` prefix). Nothing builds or publishes from the tag on GitHub. The release
pipelines run in a private counterpart of this repository, which
publishes the NuGet package `IF.Scenario.Proto`. The Go module is released
from `scenario-proto-go`.

<!-- toc -->
- [Before the release](#before-the-release)
- [The release](#the-release)
- [The Go module](#the-go-module)
- [Provenance](#provenance)
- [The parity checklist](#the-parity-checklist)
- [Setting up the repository](#setting-up-the-repository)
<!-- tocstop -->

## Before the release

Open a release pull request that:

1. Replaces every `[Since next]` in the protos with `[Since x.y.z]`.
2. Runs `make chlog-update VERSION=x.y.z`, which moves the fragments in
   `.chloggen/` into [CHANGELOG.md](CHANGELOG.md). (For `0.1.0` only, rename
   the hand-written `Unreleased` section to `0.1.0` instead: it predates the
   fragments.)
3. Passes `make release-check` (no `[Since next]` left, no fragment left).
4. Carries the [parity checklist](#the-parity-checklist) in its description,
   with every row ticked or justified.

Merge it after review, as for any pull request.

## The release

1. **Tag.** A maintainer creates the tag `x.y.z` on the merged commit on
   `main`, on GitHub. A ruleset stops everyone else from creating, moving or
   deleting a tag (`.github/rulesets/release-tags.json`). Maintainers never
   move or delete a release tag: publish a new version instead.
2. **Mirror.** A pipeline in the private counterpart copies the
   name of the highest strict `x.y.z` tag. It reads tags with
   `git ls-remote` and needs no GitHub credential.
3. **Build.** The copied tag starts the release pipeline. It checks out this
   repository at that tag, fails unless the commit is on `main` and the
   version equals the tag, generates C#, runs the conformance vectors against
   the C# decoder, and packs `IF.Scenario.Proto`.
4. **Approve and publish.** The push to NuGet waits for an approval in a
   protected environment. The approver checks the version and the parity
   checklist on the release pull request first.

GitHub Actions in this repository build and test pull requests only. They
hold no secrets and publish nothing.

## The Go module

`scenario-proto-go` holds the generated Go code and the Go reference decoder,
with this repository as a submodule pinned at a release tag. Renovate opens a
pull request there when a new `x.y.z` tag appears here. After it merges, a
maintainer creates the matching `vX.Y.Z` tag on
`scenario-proto-go`. The Go module proxy reads that tag directly; there is no
publish job.

## Provenance

- The NuGet build is deterministic (`ContinuousIntegrationBuild=true`) and
  produces an SBOM.
- **No SLSA level is claimed.** SLSA Build L1 needs provenance, and this
  release path does not produce provenance yet.

## The parity checklist

Copy this into the release pull request. Tick each row, or write the
justified difference next to it. A practice OpenTelemetry adopts that has no
row here yet blocks the next release until it gets one.

```markdown
- [ ] P1  Stability promise: the Stability Definition in docs/stability.md matches the release.
- [ ] P2  Maturity table: binary and JSON maturity in docs/stability.md are current for every package.
- [ ] P3  Interop: every addition since the last release says how old and new senders and receivers interoperate.
- [ ] P4  Experiments live in `development` packages; any package going Stable drops the suffix.
- [ ] P5  No field deleted; deprecated fields `reserved` by number and name after the window; enum zero values `_UNSPECIFIED`.
- [ ] P6  Every `[Since next]` stamped with this version (`make release-check`).
- [ ] P7  `buf breaking` (WIRE_JSON) green against the previous tag (the `breaking-change` job).
- [ ] P8  Changelog fragments validated and assembled into CHANGELOG.md (`make release-check`).
- [ ] P9  Nothing deprecated before its replacement is Stable; no removal inside "at least two minor releases or six months, whichever happens later".
- [ ] P10 No release tag was moved or deleted; consumers pin by tag; every known consumer still builds against `main`.
- [ ] P11 New attributes are in `semconv/registry/` with a stability level; no OpenTelemetry name shadowed.
- [ ] P12 Every merged pull request had an independent review and a code owner approval; no author approved their own change.
- [ ] P13 The support window in docs/stability.md is one the project can staff.
- [ ] P14 Changes to a Stable package had a design note in `docs/proposals/` before the code.
- [ ] P15 The monthly parity review is current: OpenTelemetry's CONTRIBUTING.md, RELEASING.md, README stability text and maturity levels re-read and diffed against this list.
```

## Setting up the repository

1. **Rulesets.** `.github/rulesets/` records the rules set on this
   repository. Change both together. The files leave out who may bypass a
   rule.
   - `main.json`: the `main` branch. Pull requests only, signed commits,
     linear history, code owner review, the latest push approved by someone
     other than its pusher, and the `ci` check. `ci` passes only when every
     job in `build-check.yaml` passed. CodeQL reports its own result and is
     not required.
   - `release-tags.json`: only maintainers create, move or delete tags.
2. **Who approves.** A maintainer approves a pull request whose last change
   someone else pushed. Merge by squash.
3. **Fork pull requests.** Set "Require approval for all outside
   collaborators" for workflows from forks.
