# Contributing to scenario-proto

Thank you for helping. This repository follows `opentelemetry-proto`'s
practices; where it departs, [docs/requirements.md](docs/requirements.md)
says why.

<!-- toc -->
- [Before you start](#before-you-start)
- [Build and check](#build-and-check)
- [Rules for proto changes](#rules-for-proto-changes)
- [Changelog](#changelog)
- [Attributes](#attributes)
- [Review](#review)
- [Commit signing and branch rules](#commit-signing-and-branch-rules)
- [Pull requests from forks](#pull-requests-from-forks)
- [Reporting issues](#reporting-issues)
- [Code of conduct](#code-of-conduct)
- [License](#license)
<!-- tocstop -->

## Before you start

- Open an issue for anything larger than a fix, so the design is agreed
  before the code.
- A change to a `Stable` package needs a design note in
  [docs/proposals](docs/proposals/README.md), reviewed and merged first.
- Clone with submodules: `git clone --recurse-submodules`.

## Build and check

You need Docker and GNU Make. Every tool runs from an image pinned by digest
in `dependencies.Dockerfile`.

```sh
make docker-pull          # build the toolchain image, pull the doc tools
make gen-go gen-csharp    # generate into gen/ (never committed)
make lint                 # buf lint, then the contract checks
make checks-test          # unit tests of tools/checks
make conformance          # the golden vectors
make breaking-change      # buf breaking against the last x.y.z tag
make markdownlint
```

`make lint` runs `tools/checks` over a descriptor set of the workspace. It
checks the import direction, `BaselinePayload` and `Payload` parity, the
baseline bans, the enum convention and the `go_package` allowlist. CI runs
all of the above, and `dotnet test` of the C# package, on every pull
request.

## Rules for proto changes

These are copied from `opentelemetry-proto`, with `[Since next]` and the
deprecation window from the OpenTelemetry specification.

- **Never delete a field.** Deprecate it, and after the deprecation window
  mark its number and name `reserved`. Never reuse or renumber a field.
- **Stability:** what a `Stable` package promises, the maturity table, the
  experiment and deprecation rules and the support window are in
  [docs/stability.md](docs/stability.md). Change that page in the same pull
  request as any change that affects it; the release checklist in
  [RELEASING.md](RELEASING.md#the-parity-checklist) checks it.
- **Deprecation window:** nothing is deprecated until its replacement is
  `Stable`, and a deprecated element is kept for at least two minor releases or six months, whichever happens later.
- **Enum zero values** end in `_UNSPECIFIED`.
- **Mark new elements.** Every new field, message or enum value carries
  `[Since next]` in its comment. At release it is replaced with the version.
- **JSON names are contract.** `buf breaking` runs with `WIRE_JSON`, so a
  rename that breaks the JSON encoding fails CI.
- **The baseline half stays healthy.** No `google.protobuf.Any`, no span
  status, no extension ranges, and no error attributes in data (see the
  [specification](docs/specification.md#the-baseline-attribute-ban)).
- **Interop.** Every addition says how old and new senders and receivers
  behave, in the pull request's Interop section.
- **The refusal rule changes only with vectors.** A change to the rule adds or
  edits conformance vectors in the same pull request
  ([conformance/README.md](conformance/README.md)).

## Changelog

Every pull request that affects readers or producers adds a fragment:

```sh
make chlog-new        # copies .chloggen/TEMPLATE.yaml
make chlog-validate   # CI runs this
```

A pull request that changes nothing a reader would notice (CI, tooling,
typos) starts its title with `[chore]` and needs no fragment.

## Attributes

An attribute this repository defines, such as `immersivefusion.synthetic`,
lives in [semconv/registry](semconv/registry/immersivefusion.yaml) with its
own stability level. Reuse an OpenTelemetry semantic convention name wherever
one exists, and never define a name that shadows one. Renames happen only by
deprecation.

## Review

OpenTelemetry asks for approvals from several companies. This project has
one maintaining company, so it cannot meet that count. The closest honest
equivalent, applied to every pull request:

- **The author never approves their own change.**
- Every pull request gets an independent adversarial review, with the
  report linked from the pull request.
- A maintainer approves as code owner ([CODEOWNERS](.github/CODEOWNERS)).
  The latest push must be approved by someone other than its pusher
  ([RELEASING.md](RELEASING.md#setting-up-the-repository)).
- Commits are signed, and pull requests are squash or rebase merged.

## Commit signing and branch rules

`main` requires a **verified signature on every commit**, so a single
unsigned commit anywhere in your branch blocks the merge even after the
change is approved. Commits made in the GitHub web editor are signed
automatically; commits pushed from your own machine are not, unless you have
set that up. If you already push over SSH, reuse that key:

```sh
git config --global gpg.format ssh
git config --global user.signingkey ~/.ssh/id_ed25519.pub
git config --global commit.gpgsign true
```

Then add that same public key to <https://github.com/settings/keys> a second
time as a **signing** key. `git log --show-signature -1` confirms it locally,
and every commit in the pull request should show a green **Verified** badge.

The rest of what `main` enforces: linear history (rebase onto `main`, do not
merge it into your branch), one approving review from a code owner who did not
push the latest change, all review threads resolved, a green `ci` check, and
squash or rebase merges only. A new push dismisses existing approvals, so
batch your review fixes into one push where you can.

The full version, including the GPG route, is in the
[organization contribution guide](https://github.com/ImmersiveFusion/.github/blob/main/CONTRIBUTING.md).

## Pull requests from forks

Workflows from a fork run only after a maintainer approves them. CI holds no
secrets and its token is read-only, so an approved run can read the
repository and nothing more.

## Reporting issues

Open an issue. For bugs, include the package and version, the smallest
scenario that shows the problem, and what you expected versus what
happened. Report a security problem privately, as the
[security policy](https://github.com/ImmersiveFusion/.github/blob/main/SECURITY.md)
describes, never in an issue.

## Code of conduct

Be decent. We follow the spirit of the
[Contributor Covenant](https://www.contributor-covenant.org/): no harassment,
assume good faith, keep it about the work.

## License

By contributing, you agree your contributions are licensed under the
repository's [Apache-2.0 license](LICENSE).
