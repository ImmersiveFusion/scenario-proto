# Changelog

Entries are written as fragments in [.chloggen/](.chloggen/TEMPLATE.yaml),
one per pull request, and assembled here at release by
`make chlog-update VERSION=x.y.z`, below the marker.

<!-- next version -->

## 0.1.1

The tag `0.1.1` is on the same commit as `0.1.0` and holds the same format.
It exists so that `scenario-proto-go` can release `v0.1.1` for it, because
that module's `v0.1.0` is retracted.

## 0.1.0

### New components

- `baseline`: the `immersivefusion.proto.baseline.v1development` package,
  the system when it is healthy (`Graph`, `Service`, `Operation`, `Call`,
  `Traffic`) and `BaselinePayload`.
- `chaos`: the `immersivefusion.proto.chaos.v1development` package, the
  faults (`Chaos`, `Fault`, `Target`, `Selector`, `Binding`).
- `payload`: the `immersivefusion.proto.payload.v1development` package,
  `Payload`, the merge of the two halves.
- `spec`: the specification, with the refusal rule, the baseline attribute
  ban, the graph digest and the synthetic marker.
- `conformance`: golden vectors for the refusal rule, with expected results
  for the Go and C# reference decoders.
- `semconv`: the attribute `immersivefusion.synthetic`, in Development.

The OpenTelemetry protos are pinned at `v1.11.1`.
