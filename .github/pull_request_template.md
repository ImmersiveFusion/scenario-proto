<!-- markdownlint-disable-file MD041 -->
## What this changes

<!-- One or two sentences. Link the issue. -->

## Interop

<!--
Required for any change to a .proto file or to docs/specification.md
(parity row P3). Say how each pairing behaves:
- an old sender with a new receiver;
- a new sender with an old receiver;
- the binary and the JSON or YAML encodings, if they differ.
Write "No wire or JSON change" if that is true.
-->

## Checklist

- [ ] A changelog fragment in `.chloggen/` (`make chlog-new`), or the title starts with `[chore]`.
- [ ] Every new field, message or enum value carries `[Since next]` in its comment.
- [ ] No field was deleted or renumbered. A field to retire is deprecated, then `reserved` by number and name after the deprecation window.
- [ ] New attribute keys are in `semconv/registry/`, and no OpenTelemetry semantic convention name is shadowed.
- [ ] `make lint conformance` pass locally, or CI shows them green.
- [ ] A change to a Stable package has a design note in `docs/proposals/`, reviewed before this pull request.
- [ ] An independent review is linked (the author never approves their own change; CONTRIBUTING.md).

**Release pull request?** Copy the parity checklist (P1 to P15) from
[RELEASING.md](../RELEASING.md) into this description and tick or justify
every row.
