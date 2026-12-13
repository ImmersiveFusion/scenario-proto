# IF.Scenario.Proto

C# types for the Immersive Fusion scenario protos, and a strict reference decoder.

A scenario has two halves, merged in one `Payload`:

- **baseline**: a software system when it is healthy (its services, operations, calls and traffic);
- **chaos**: the faults that break it, acting on telemetry only.

The package holds:

| Namespace | What |
| --- | --- |
| `IF.Scenario.Proto.Baseline.V1Development` | The baseline messages (`Graph`, `Service`, `Operation`, `Call`, `Traffic`, ...) |
| `IF.Scenario.Proto.Chaos.V1Development` | The chaos messages (`Chaos`, `Fault`, `Target`, `Selector`, ...) |
| `IF.Scenario.Proto.Payload.V1Development` | `Payload`, the merge of the two |
| `IF.Scenario.Proto.Otlp.*` | The OpenTelemetry `common`, `resource` and `trace` types the protos import, generated from the pinned OpenTelemetry proto release under their own namespace so they never clash with another OpenTelemetry package |
| `IF.Scenario.Proto` | `PayloadDecoder`, `GraphDigest`, `JsonCanonicalizer` |

Every package is `v1development`: it may change in any release until it reaches release candidate.

## Decode a payload

```csharp
using IF.Scenario.Proto;

byte[] bytes = File.ReadAllBytes("object-store-outage.json");
PayloadDecodeResult result = PayloadDecoder.DecodeStrict(bytes, PayloadFormat.Json);

if (result.IsRefused)
{
    Console.Error.WriteLine($"{result.Code}: {result.Reason}");
    return;
}

var payload = result.Payload!;
string digest = GraphDigest.Compute(payload.Baseline);
```

`DecodeStrict` never throws for a bad input. It returns a refusal with a code and a reason.

## The strict rules

The full rules are in `docs/specification.md` in the repository. In short:

- **Every format:** the baseline graph is required. A payload without it (binary field 1 absent, or `baseline` absent or `null`) is refused.
- **No chaos has one spelling:** `chaos` absent, `"chaos": {}`, or binary field 3 once with length 0. `"chaos": null`, a bare YAML `chaos:`, `{"faults": []}`, `{"name": ""}`, field 3 twice, and field 3 bytes that decode to an empty chaos are all refused.
- **Binary:** any field the schema does not define, at any depth, is a refusal.
- **JSON:** one well-formed UTF-8 value with no duplicate keys, no field set twice through its proto name and its JSON name, and at most one member per oneof; then strict ProtoJSON, where an unknown field is an error.
- **YAML:** UTF-8 with no byte order mark, one document, no anchors, aliases, merge keys, duplicate keys or explicit tags (`!` included). Plain scalars resolve by the YAML 1.2 core schema only, so `2001-02-03` and `1_000` are strings and `010` is ten. It is converted to JSON and the JSON rule applies.
- **Values and limits:** at most 1 MiB of input and 64 message levels; valid UTF-8 strings; defined enum values, with `Operation.kind` SERVER, CONSUMER or INTERNAL; a finite, non-negative `requests_per_second`; Durations not negative, in range and normalized, and in JSON spelled `^-?(0|[1-9][0-9]{0,11})(\.[0-9]{1,9})?s$`; a 64-bit integer as a JSON number at most 2^53 (larger ones as strings); standard padded base64; no `key_strindex` or `string_value_strindex`; no empty attribute key; no YAML directives; binary field 3 in its shortest form.
- **Baseline meaning:** no attribute in the graph, resource, operation or call attribute lists may use `http.response.status_code`, `rpc.grpc.status_code`, `error.type` or `exception.*`, or set span status through `otel.status_code` or `otel.status_description`. Those belong to chaos. A key inside a kvlist value is data and is not checked.

This decoder reads the full payload and accepts valid chaos. A producer that sends real traffic uses the Go baseline-only decoder instead, which refuses any chaos.

## The graph digest

`GraphDigest.Compute(graph)` is the lowercase hex SHA-256 of the graph's ProtoJSON (JSON field names, no unpopulated fields, enum names) after RFC 8785 canonicalization. Compute it only on a graph from an accepted decode. A chaos set can pin itself to one graph by this digest.

## Building from source

The generated code is not committed. You need Git, Docker on an x86-64 machine, GNU Make with a Bash shell, and the .NET SDK 8.0 or newer. Clone with the OpenTelemetry submodule, generate the C#, then test:

```sh
git clone --recurse-submodules https://github.com/ImmersiveFusion/scenario-proto.git
make -C scenario-proto docker-pull
make -C scenario-proto gen-csharp
dotnet test scenario-proto/csharp/IF.Scenario.Proto.sln
```

If the build stops with error `IFSP0001`, the generated C# is missing: run `make gen-csharp` again from the repository root. To use the package from source in your own project, reference `csharp/src/IF.Scenario.Proto/IF.Scenario.Proto.csproj`; the repository README has a step-by-step quick start.

## License

Apache-2.0. Copyright 2026 ImmersiveFusion.
