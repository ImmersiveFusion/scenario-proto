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

`DecodeStrict` never throws for a bad input. It returns a refusal with a code and a reason. It reads the full payload and accepts valid chaos; a producer that sends real traffic uses the Go baseline-only decoder in [scenario-proto-go](https://github.com/ImmersiveFusion/scenario-proto-go) instead, which refuses any chaos.

`GraphDigest.Compute` returns the graph digest: a SHA-256 fingerprint of the baseline graph that every conforming reader computes the same way. Compute it only on a graph from an accepted decode.

## More

- The strict rules, the encodings and the graph digest: [docs/specification.md](https://github.com/ImmersiveFusion/scenario-proto/blob/main/docs/specification.md).
- Use this package from source, step by step: the quick start in the [repository README](https://github.com/ImmersiveFusion/scenario-proto).
- Build and test it: [CONTRIBUTING.md](https://github.com/ImmersiveFusion/scenario-proto/blob/main/CONTRIBUTING.md).

## License

Apache-2.0. Copyright 2026 ImmersiveFusion.
