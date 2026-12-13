# Design goals

These goals explain the choices in the [specification](specification.md).
When two goals pull against each other, the earlier one wins.

1. **A reader that sends real traffic can never act on a fault.** The
   baseline half and the chaos half are separate packages, and the import
   direction is one way (payload, then chaos, then baseline). A producer that
   sends real traffic links the baseline package only and reads every payload
   through `BaselinePayload`. Any chaos reaches it as an unknown field, and it
   refuses. This is checked in code (the parity and import checks, the
   conformance vectors), not only stated.

2. **One file for every producer.** Every producer reads the same `Payload`:
   the baseline half, its traffic, and a chaos half that may be empty. An
   empty chaos is the healthy run. Running the same file with and without its
   chaos gives the same system before and during the failure.

3. **Build on OpenTelemetry, do not copy it.** The packages import
   OpenTelemetry's `common`, `resource` and `trace` protos from a pinned
   submodule. A service is an OpenTelemetry `Resource`, an attribute is a
   `KeyValue`, a span kind is a `Span.SpanKind`. A producer copies these into
   the telemetry it exports. Attribute names come from OpenTelemetry's
   semantic conventions wherever a name exists.

4. **One spelling for each meaning.** An empty chaos has one spelling
   (absent, or `{}`). Duplicate keys, unknown fields, YAML anchors and merge
   keys are refused. Two inputs that mean the same thing to a reader should
   look the same to a person reviewing them.

5. **Declarative faults that act on telemetry only.** A fault describes what
   the telemetry shows while it holds: a status, an HTTP status mix, added
   latency, exception events, a missing span. It never runs anything, and it
   never touches a real request.

6. **Traceable to a source.** A chaos set can cite where the failure is
   described (`SourceRef`), such as a public postmortem, so a reviewer can
   check each fault against the record.

7. **Mirror OpenTelemetry's rigor.** The repo is laid out like
   `opentelemetry-proto`, copies its stability promise, maturity table
   ([stability.md](stability.md)),
   changelog and deprecation practice, and lists every departure in
   [requirements.md](requirements.md).

## Non-goals

- **Running chaos against real systems.** This format describes telemetry.
  It is not a fault-injection tool.
- **A gRPC service.** A payload is a file format; there is no
  `collector/*_service.proto`.
- **Copies of real production telemetry** as a scenario source. That needs
  its own design and review before it could be added.
- **Every language.** Bindings are generated for Go and C#, the languages of
  the current readers.
