# scenario-proto specification

**Status:** [Development](../README.md#maturity-level). Every package is
`v1development`.

This document defines what a scenario is on the wire, which encodings a
reader accepts, the exact rule by which a strict reader refuses an input, the
graph digest, and the rules for the telemetry a producer makes from a
scenario. The key words MUST, MUST NOT, SHOULD and MAY are used as in
[RFC 2119](https://www.rfc-editor.org/rfc/rfc2119).

<!-- toc -->
- [Messages](#messages)
- [Encodings](#encodings)
- [The refusal rule](#the-refusal-rule)
  - [Rules for every strict reader](#rules-for-every-strict-reader)
  - [The baseline reader](#the-baseline-reader)
  - [The full reader](#the-full-reader)
  - [Summary](#summary)
- [The baseline attribute ban](#the-baseline-attribute-ban)
- [The graph digest](#the-graph-digest)
- [Producing telemetry](#producing-telemetry)
  - [Chaos acts on telemetry only](#chaos-acts-on-telemetry-only)
  - [The synthetic marker](#the-synthetic-marker)
  - [Producers that send real traffic](#producers-that-send-real-traffic)
- [Limits for readers](#limits-for-readers)
<!-- tocstop -->

## Messages

A scenario is one `Payload`
(`immersivefusion.proto.payload.v1development.Payload`):

| Field | Number | Type | Meaning |
| --- | --- | --- | --- |
| `baseline` | 1 | `baseline.v1development.Graph` | The system when it is healthy: services, operations and calls. Required: a payload without it is refused. |
| `traffic` | 2 | `baseline.v1development.Traffic` | The traffic the system carries. |
| `chaos` | 3 | `chaos.v1development.Chaos` | The faults. May be empty: an empty chaos is the baseline run. |

`BaselinePayload` (`immersivefusion.proto.baseline.v1development.BaselinePayload`)
is a view of the same bytes that carries only the baseline half. Its fields 1
and 2 equal `Payload` fields 1 and 2 in number, name, JSON name, type and
cardinality. It has no field 3 and does not reserve 3 or `"chaos"`, so a
reader that decodes a `Payload` through it sees any chaos as an unknown field.
CI checks this parity on every pull request.

The packages import one way: `payload` imports `chaos` and `baseline`,
`chaos` imports `baseline`, and `baseline` imports only OpenTelemetry protos
and Google well-known types. A reader that runs the baseline case only links
the `baseline` package, so the chaos types are not in its binary.

## Encodings

A scenario has three encodings. Each reader MUST state which it accepts.

- **Binary:** the protobuf binary encoding of `Payload`.
- **JSON:** the
  [proto3 JSON mapping](https://protobuf.dev/programming-guides/json/) of
  `Payload`, in UTF-8 with no byte order mark, with the stricter rules
  below.
- **YAML:** one document in YAML syntax, in UTF-8 with no byte order mark
  and with no directives, read by the restricted rules below (no anchors,
  aliases, merge keys or tags; plain scalars by the YAML 1.2 core schema
  only). It is not "any YAML 1.2 document": what a general YAML library
  accepts beyond these rules is refused. YAML is an authoring convenience:
  it is converted to JSON, then read by the JSON rule.

## The refusal rule

There are two reference decoders, one per language, and every reader built
on this format SHOULD behave like one of them:

- **The baseline reader**, `DecodeBaselineStrict(bytes, format)`, in Go, in
  `scenario-proto-go`. It reads a payload through `BaselinePayload` and runs
  the baseline case only. A producer that sends real traffic uses it.
- **The full reader**, `PayloadDecoder.DecodeStrict`, in C#, in the
  `IF.Scenario.Proto` NuGet package. It reads the whole `Payload` and
  accepts valid chaos.

A refusal is the whole result: a reader that refuses an input MUST NOT act on
any part of it. The text of an error message is not part of this rule.

### Rules for every strict reader

**Every format.**

1. The baseline graph is required. A payload without it is refused: binary
   `Payload` field 1 absent, or the JSON or YAML `baseline` key absent or
   `null` (in YAML also `~` or a bare `baseline:`). A graph that is present
   but empty (`"baseline": {}`, or field 1 with length 0) is accepted.
2. The [baseline attribute ban](#the-baseline-attribute-ban) applies.
3. The input is at most 1 MiB (1,048,576 bytes), and messages nest at most
   64 levels deep, the `Payload` being level 1 (see
   [Limits for readers](#limits-for-readers)). Anything a reader accepts
   within these limits has a graph digest.
4. **Values.** These are refused wherever they occur in the decoded payload:
   - a string that is not valid UTF-8 (binary strings included);
   - an enum number the schema does not define;
   - an `Operation.kind` other than `SPAN_KIND_SERVER`,
     `SPAN_KIND_CONSUMER` or `SPAN_KIND_INTERNAL` (absent, `UNSPECIFIED`,
     `CLIENT` and `PRODUCER` are refused: a call makes the client and
     producer spans);
   - a `Traffic.requests_per_second` that is not finite or is negative;
   - a `google.protobuf.Duration` that is negative, out of range or not
     normalized: `seconds` MUST be in 0 to 315,576,000,000 and `nanos` in
     0 to 999,999,999;
   - a `KeyValue.key_strindex` that is not zero, or an
     `AnyValue.string_value_strindex` that is set (to any value). These
     refer to a profiling dictionary that a scenario does not have.

**Binary.**

1. Malformed protobuf (a bad tag, a truncated field, an invalid length) is
   refused.
2. An unknown field, at any depth, is refused. For the baseline reader,
   field 3 of the payload is handled by the baseline rule below, not by this
   one.
3. Payload field 3 MUST have wire type 2 (length-delimited). Any other wire
   type is refused.
4. Payload field 3 MUST occur at most once. A second occurrence is refused,
   even when both are empty.
5. A payload field 3 with a non-zero length that decodes to an empty `Chaos`
   message (for example the two bytes `0a 00`, a `name` of `""` written
   out) is refused: it is the binary form of rule 5 for JSON.
6. Payload field 3's tag and length MUST each be in their shortest varint
   form. So an empty chaos is exactly the two bytes `1a 00`; `9a 00 00` and
   `1a 80 00` are refused.

**JSON.**

1. The input MUST be exactly one JSON object ([RFC 8259](https://www.rfc-editor.org/rfc/rfc8259)),
   in valid UTF-8 with no byte order mark. Trailing content is refused.
2. A duplicate key in any object, at any depth, is refused. (Most JSON
   parsers keep the last value; a strict reader MUST check before it decodes.)
3. Decoding is strict: an unknown field, at any depth, is refused. In Go
   this is `protojson.UnmarshalOptions{DiscardUnknown: false}`; in C# it is
   `JsonParser.Settings.WithIgnoreUnknownFields(false)`.
4. `"chaos": null` is refused. An empty chaos has one spelling: `chaos`
   absent, or `"chaos": {}` (an object with no members; whitespace inside the
   braces is allowed).
5. A `chaos` object that has members but decodes to an empty `Chaos` message
   (for example `{"faults": []}` or `{"name": ""}`) is refused, for the same
   reason. A member with presence, such as `{"graph": {}}`, makes the message
   non-empty.
6. A `chaos` value that is not an object is refused.
7. An integer field (32-bit or 64-bit) written as a JSON number MUST be a
   whole number once its exponent is applied, decided from the text:
   `7`, `7.0` and `70e-1` are whole; `1.5` and `1e-400` are not (a reader
   that goes through a double would round `1e-400` to an accepted 0). A
   64-bit integer field (`int64`, `uint64`, `sint64`, `fixed64`,
   `sfixed64`) written as a JSON number MUST also have a magnitude of at most
   2^53 (9,007,199,254,740,992). Write a larger value as a string, which
   the mapping allows: `"intValue": "9007199254740993"`. (Some ProtoJSON
   parsers read a number through a double and round it.) The test is exact,
   on the number's text, whatever its spelling (`1e16` is refused).
8. A `google.protobuf.Duration` string MUST match
   `^-?(0|[1-9][0-9]{0,11})(\.[0-9]{1,9})?s$` (the whole string): no `+`,
   no leading zeros but `0`, a digit on both sides of a dot. `"1.5s"` is
   accepted; `"+1s"`, `".5s"`, `"1.s"` and `"01s"` are refused.
9. A `bytes` value MUST be standard, padded base64
   ([RFC 4648 section 4](https://www.rfc-editor.org/rfc/rfc4648#section-4)):
   `"aGk="` is accepted; `"aGk"` and the URL-safe `"-_8="` are refused.

**YAML.**

1. The input MUST be valid UTF-8 with no byte order mark, and hold exactly
   one document. U+0085, U+2028 and U+2029 are refused anywhere in the
   input, comments included: YAML 1.1 reads them as line breaks and YAML
   1.2 does not, so libraries disagree. An empty input is refused, and so
   is a second document,
   even an empty one after a `---` marker. Every directive (`%YAML`,
   `%TAG` or any other) is refused: the first line that is not blank and
   not a comment MUST NOT start with `%`.
2. Anchors (`&name`), aliases (`*name`) and merge keys (a plain `<<` key)
   are refused. A quoted `"<<"` is an ordinary key.
3. Every explicit tag is refused: `!!str`, `!!int`, `!local`, `!<uri>`, and
   the non-specific tag `!`. This holds for scalars, mappings, sequences and
   keys.
4. A mapping key MUST be a scalar. The key is its text as written, after
   unquoting; keys are not resolved to numbers or booleans. A duplicate key
   in any mapping, compared after unquoting, is refused.
5. The document is converted to JSON: a mapping becomes an object (in its
   order), a sequence an array, and a scalar as follows.
   - A quoted (`'...'`, `"..."`) or block (`|`, `>`) scalar is a string.
   - A plain scalar resolves by the YAML 1.2 core schema, and only by it:

     | Plain scalar | JSON |
     | --- | --- |
     | empty, `~`, `null`, `Null`, `NULL` | `null` |
     | `true`, `True`, `TRUE`, `false`, `False`, `FALSE` | `true`, `false` |
     | `[-+]?[0-9]+` | the integer, in decimal, exact at any size; leading zeros do not make it octal (`010` is 10) |
     | `0o[0-7]+`, `0x[0-9a-fA-F]+` | the integer, in decimal |
     | `[-+]?(\.[0-9]+\|[0-9]+(\.[0-9]*)?)([eE][-+]?[0-9]+)?` | the same number as a JSON number (`.5` is `0.5`, `1.` is `1`, `+1.5` is `1.5`) |
     | `[-+]?\.(inf\|Inf\|INF)`, `\.(nan\|NaN\|NAN)` | the strings `"Infinity"`, `"-Infinity"`, `"NaN"` |
     | anything else | a string |

     So forms that YAML 1.1 or some YAML libraries read as other types are
     strings here: `yes`, `on`, `2001-02-03`, `1_000`, `0b101`.
6. The JSON rules above then apply to the result. So `chaos: null`,
   `chaos: ~` and a bare `chaos:` are all refused. Quote a string that looks
   like a number or a boolean: `stringValue: "503"`.

### The baseline reader

On top of the rules for every strict reader:

- **Binary:** payload field 3 is accepted only with length 0, once. A
  field 3 with any bytes is refused.
- **JSON and YAML:** `chaos` is accepted only when absent or exactly `{}`.
  Any other value is refused.

Its refusal message SHOULD say that the payload carries chaos and that the
reader runs the baseline case only. It refuses before it opens any
connection.

### The full reader

On top of the rules for every strict reader, it accepts a non-empty chaos.
The strict rules apply inside the chaos half too: an unknown field there is
refused.

### Summary

| Input | Baseline reader | Full reader |
| --- | --- | --- |
| chaos absent | accept | accept |
| binary field 3, length 0, once | accept | accept |
| JSON or YAML `chaos: {}` | accept | accept |
| non-empty chaos | refuse | accept |
| JSON or YAML chaos with only a member that has presence, such as `{"graph": {}}` | refuse | accept |
| baseline graph absent or `null` | refuse | refuse |
| binary field 3 twice, or with a wire type other than 2 | refuse | refuse |
| `chaos: null`, a bare `chaos:`, or an empty chaos spelled other than `{}` or binary length 0 | refuse | refuse |
| an unknown field at any depth | refuse | refuse |
| a duplicate key (JSON or YAML) | refuse | refuse |
| a YAML anchor, alias, merge key, explicit tag or directive, or a second document | refuse | refuse |
| a value rule broken: a Duration, enum, `Operation.kind`, `requests_per_second`, strindex or invalid UTF-8 | refuse | refuse |
| a 64-bit integer as a JSON number above 2^53, a Duration string in another spelling, bytes not padded standard base64 | refuse | refuse |
| binary field 3 with a tag or length not in its shortest form | refuse | refuse |
| more than 1 MiB of input, or messages nested more than 64 levels | refuse | refuse |
| a banned attribute key in the baseline half | refuse | refuse |
| a banned key inside an attribute's kvlist value | accept | accept |

The [conformance vectors](../conformance/README.md) pin every row, for both
decoders.

## The baseline attribute ban

The baseline half describes the system when it is healthy, so it never
carries an error. A strict reader MUST refuse a payload in which any
attribute in the baseline half uses one of these keys:

- `http.response.status_code`
- `rpc.grpc.status_code`
- `error.type`
- any key that starts with `exception.`
- `otel.status_code` and `otel.status_description`

The last two are how OpenTelemetry carries span status outside OTLP, so a
baseline attribute with either key would set span status, and the baseline
never sets span status. The schema backs this up: the baseline package has
no field of type `Status` or `Status.StatusCode`, no `google.protobuf.Any`,
and no extension ranges. `make lint` checks the schema; the decoders check
the keys.

An attribute in these lists MUST also have a non-empty `key`, and no
`KeyValue` or `AnyValue` anywhere in the baseline may set `key_strindex`
or `string_value_strindex` (see the value rules above).

"The baseline half" is every `KeyValue` list in `Payload.baseline`, and
only these four: `Graph.attributes`, each `Service.resource.attributes`,
each `Operation.attributes` and each `Call.attributes`. `Payload.traffic`
holds no attributes. The ban applies to the `key` of each `KeyValue` in
those lists. A key inside an attribute's value (an `AnyValue` that is a
`kvlist_value`, or an array of them) is data, not an attribute key, and is
not checked. The chaos half MAY use every one of these keys: that is where
errors and status are described.

## The graph digest

The graph digest identifies a baseline graph, so that a chaos set can be
pinned to the graph it was written for (`Chaos.graph.sha256`).

1. The digest is computed only after a strict decode that accepted the
   input. An input a reader refused never has a digest.
2. The subject is the decoded `Graph` message (`Payload.baseline`).
3. Serialize it with the proto3 JSON mapping, with these options: field
   names in their JSON form (lowerCamelCase, not the proto names), fields
   with default values omitted, and enum values as names, not numbers. In
   Go: `protojson.MarshalOptions{UseProtoNames: false, EmitUnpopulated: false, UseEnumNumbers: false}`.
   In C#: `JsonFormatter.Settings.Default.WithPreserveProtoFieldNames(false).WithFormatDefaultValues(false).WithFormatEnumsAsIntegers(false)`.
   A `google.protobuf.Duration` is written as the mapping defines it, with
   0, 3, 6 or 9 fractional digits, the fewest that are exact: 2 seconds is
   `"2s"`, 1.5 seconds is `"1.500s"`, 25 milliseconds is `"0.025s"`. Both
   libraries above write it that way, whatever spelling the input used.
4. Canonicalize that JSON with the JSON Canonicalization Scheme,
   [RFC 8785](https://www.rfc-editor.org/rfc/rfc8785).
5. Take the SHA-256 of the canonical bytes. The digest is the 64-character
   lowercase hex string.

An optional whole-payload digest is computed the same way over the decoded
`Payload`. A reader that runs the baseline case only computes the graph
digest only: it cannot compute a whole-payload digest without the chaos
types.

## Producing telemetry

A producer turns a scenario into OpenTelemetry telemetry. The baseline half
already uses OpenTelemetry's `Resource` and `KeyValue` types, so a producer
copies them into the `ResourceSpans` it exports rather than translating them.
Traces come first; logs and metrics are added later as new fields.

### Chaos acts on telemetry only

The chaos half is declarative. It alters the spans a producer makes or
copies: their status, attributes, latency and exception events, and whether
a span exists. It never makes, delays, drops or fails a real request. A
producer that sends real traffic reads through the baseline reader and never
sees chaos.

### The synthetic marker

A producer MUST set the span attribute `immersivefusion.synthetic` to `true`
on every span it made or altered while applying the chaos half. The attribute
is defined in [semconv/registry](../semconv/registry/immersivefusion.yaml).

The marker is informational. A hosted producer MAY set it on the server and
overwrite any value the client sent. Nothing may filter, hide or drop data
because of it: a forged or stripped marker must never hide a real error.

### Producers that send real traffic

`Traffic` and `Call.retries` are advisory. A producer that sends real
traffic:

- takes its endpoints, methods, rate and retries only from its own
  configuration, which binds each `OperationRef` to an endpoint it owns;
- never derives a URL from an operation id;
- clamps every advisory value by its own limits;
- refuses a graph with a cycle when it loads the scenario.

## Limits for readers

Two limits are part of the refusal rule, and both reference decoders
enforce them in every format:

- **Encoded size:** at most 1 MiB (1,048,576 bytes) of input.
- **Nesting depth:** messages nest at most 64 levels, the `Payload` being
  level 1 (`Graph` is 2, a graph attribute's `KeyValue` 3, its `AnyValue`
  4, and each array or kvlist value adds levels). A JSON or YAML text
  nests at most 128 containers, which any payload within 64 message levels
  fits, and the JCS canonicalizer of the graph digest has the same 128 cap,
  so every graph a reader accepts has a digest.

A reader that accepts scenarios from people it does not control (an upload
form, for example) SHOULD also enforce these recommended caps at parse
time:

| Limit | Cap |
| --- | --- |
| Services | 200 |
| Operations per service | 50 |
| Calls | 2,000 |
| Faults | 1,000 |
| Attributes per list | 128 |
| Run duration | 1 hour |

`SourceRef.url` MUST use `https`, and a reader that displays it MUST render
it as inert text, never as a live link it follows on its own.
