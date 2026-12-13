# Changelog

Entries are written as fragments in [.chloggen/](.chloggen/TEMPLATE.yaml),
one per pull request, and assembled here at release by
`make chlog-update VERSION=x.y.z`, below the marker.

<!-- next version -->

## Unreleased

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
