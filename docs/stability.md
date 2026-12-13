# Stability, maturity and support

What each package promises, how mature it is, how experiments and
deprecation work, how long a release is supported, and how the OpenTelemetry
protos are pinned. These rules copy `opentelemetry-proto`'s; every departure
is listed in [requirements.md](requirements.md#departures-from-opentelemetry-proto).
The release checklist in [RELEASING.md](../RELEASING.md#the-parity-checklist)
checks this page at every release.

## Maturity Level

| Component | Binary Protobuf Maturity | JSON Maturity |
| --- | --- | --- |
| baseline/* | Development | [Development](specification.md#encodings) |
| chaos/* | Development | [Development](specification.md#encodings) |
| payload/* | Development | [Development](specification.md#encodings) |

The levels are OpenTelemetry's: Development, Alpha, Beta, Release Candidate
and Stable (see OpenTelemetry's
[versioning and stability](https://github.com/open-telemetry/opentelemetry-specification/blob/main/specification/versioning-and-stability.md)).
The JSON encoding is rated on its own, because scenarios are mostly written
by hand in JSON or YAML.

## Stability Definition

A package marked `Stable` keeps these promises:

- Field types, numbers and names do not change, and neither do JSON names.
- Names of `message`s and `enum`s do not change.
- Numbers and names of `enum` choices do not change.
- Where a `message` or `enum` is declared (top level, or nested in another
  `message`) does not change.
- Package names and the directory layout do not change.
- `optional` and `repeated` on existing fields do not change.
- No existing symbol is deleted.
- The [refusal rule](specification.md#the-refusal-rule) does not
  start refusing an input it accepted, and the
  [graph digest](specification.md#the-graph-digest) of an accepted input
  does not change.

These changes are allowed:

- New fields in existing `message`s.
- New `message`s and `enum`s.
- New choices in existing `enum`s and `oneof`s.

Every allowed change must say how old and new senders and receivers
interoperate, in the binary and the JSON encodings. The pull request template
asks for it.

## Experiments

New work starts in a `development` package, such as `v1development`. When it
reaches release candidate, the suffix is dropped (`v1` instead of
`v1development`), which creates the stable package. A `development` package is
exempt from the stability promises above, and may be removed at the end of
the experiment if no `Stable` package refers to it.

A field or message that is less mature than its package says so in its
comment. Moving an experiment to `Stable` needs a review, and a design note in
[proposals](proposals/README.md).

## Deprecation

Nothing is deprecated until its replacement is `Stable`. A deprecated field,
message or enum value is kept for at least two minor releases or six months, whichever happens later.
After that it may be removed, and its number and name are then `reserved`.
Fields are never renumbered and never reused.

## Support

Only the latest minor release is supported. We publish a longer support
window only when it can be staffed.

## The OpenTelemetry pin

The OpenTelemetry protos come from the submodule
`third_party/opentelemetry-proto`, pinned at the upstream release tag
`v1.11.1`, the version of `go.opentelemetry.io/proto/otlp` that Go readers
use. CI checks that the submodule URL is exactly upstream's and that the pin
is the commit of an upstream release tag. A bump moves this pin and the
`go.opentelemetry.io/proto/otlp` version in `scenario-proto-go` together.

Clone with `git clone --recurse-submodules`, or run
`git submodule update --init` after cloning.
