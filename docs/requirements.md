# Requirements

What this repository must do, and how each requirement is checked. Each row
names the check that makes it true in code.

## The format

| # | Requirement | Checked by |
| --- | --- | --- |
| F1 | Three packages, `baseline`, `chaos` and `payload`, each `v1development`, under `immersivefusion/proto/` | `buf lint`; `tools/checks` (package and path) |
| F2 | Imports run one way: `payload` imports `chaos` and `baseline`, `chaos` imports `baseline`, `baseline` imports only OpenTelemetry and Google well-known types. No public or weak imports | `tools/checks descriptors` (imports) |
| F3 | `BaselinePayload` equals `Payload` fields 1 and 2 in number, name, JSON name, type and cardinality, with no field 3 and no reserved 3 or `"chaos"` | `tools/checks descriptors` (parity) |
| F4 | The baseline package has no `google.protobuf.Any`, no span status types, no extension ranges and no extensions | `tools/checks descriptors` (bans) |
| F5 | Every enum's zero value ends in `_UNSPECIFIED` | `tools/checks descriptors` (conventions) |
| F6 | `go_package` is exactly `github.com/ImmersiveFusion/scenario-proto-go/<package>/<version>` for our files and maps OpenTelemetry files onto `go.opentelemetry.io/proto/otlp`; `csharp_namespace` is under `IF.Scenario.Proto` | `tools/checks descriptors` (go_package) |
| F7 | No change breaks the binary or the JSON encoding of a released version | `buf breaking` with `WIRE_JSON` against the last `x.y.z` tag |
| F8 | The refusal rule is written once, byte-exact, in [specification.md](specification.md) | review |
| F9 | Every accept and refuse form of the rule has a golden vector, with the expected result per reference decoder | `make conformance`; `dotnet test` (C#); `scenario-proto-go` CI (Go) |
| F10 | Attributes this repo defines live in a registry with per-attribute stability | `semconv/registry/` |

## The OpenTelemetry dependency

| # | Requirement | Checked by |
| --- | --- | --- |
| D1 | `third_party/opentelemetry-proto` is a submodule of exactly `https://github.com/open-telemetry/opentelemetry-proto.git` | `tools/checks submodule` |
| D2 | Its pinned commit is the commit of an upstream `vX.Y.Z` release tag (today `v1.11.1`) | `tools/checks submodule` (`git ls-remote --tags`) |
| D3 | The pin equals the `go.opentelemetry.io/proto/otlp` version in `scenario-proto-go` | `scenario-proto-go` CI |
| D4 | Renovate proposes pin bumps; nothing merges them automatically | `.github/renovate.json5` |

## Generated code

| # | Requirement | Checked by |
| --- | --- | --- |
| G1 | No generated code is committed (`/gen/` is ignored) | `.gitignore`; review |
| G2 | Go and C# generate on every pull request | `build-check.yaml` (`gen-go`, `gen-csharp`) |
| G3 | Go generates `immersivefusion/**` only; C# also generates OpenTelemetry `common`, `resource` and `trace`, under `IF.Scenario.Proto.Otlp.*` | `buf.gen.yaml`, `buf.gen.csharp.yaml` |
| G4 | Every tool runs from an image pinned by digest | `dependencies.Dockerfile` |

## The repository

| # | Requirement | Checked by |
| --- | --- | --- |
| R1 | Every pull request needs a code owner's review; the latest push is approved by someone other than its pusher | `.github/CODEOWNERS`; `.github/rulesets/main.json` |
| R2 | Only maintainers create a release tag, and they never move or delete one | `.github/rulesets/release-tags.json` for everyone else; the maintainers' own practice |
| R3 | Pull request CI holds no secrets, runs on `pull_request` only, and has a read-only token | `build-check.yaml`; `zizmor` |
| R4 | Every action is pinned by full commit SHA | review; `zizmor` |
| R5 | Every change that affects readers has a changelog fragment | `make chlog-validate` |
| R6 | A release is built only from a commit on `main`, and every row of the parity checklist is met or justified | [RELEASING.md](../RELEASING.md) |

## Departures from opentelemetry-proto

| # | opentelemetry-proto | scenario-proto | Why |
| --- | --- | --- | --- |
| D1 | `buf.yaml` v1, breaking `WIRE`, no lint | v2 workspace, lint, breaking `WIRE_JSON` | Scenarios are authored in JSON and YAML, so JSON names are contract |
| D2 | No cross-package import rules | The import direction is checked | Chaos never flows into the baseline half |
| D3 | No dependencies | OpenTelemetry protos as a pinned, URL-checked submodule, a second buf module | We import `common`, `resource` and `trace` |
| D4 | gRPC service protos | None | A payload is a file format |
| D5 | No C# package | NuGet `IF.Scenario.Proto`, with the OpenTelemetry types generated under our namespace | A C# reader exists |
| D6 | Releases through the GitHub interface | A GitHub tag, then a release pipeline in a private counterpart | See [RELEASING.md](../RELEASING.md) |
| D7 | FOSSA | None | It needs a third-party account |
| D8 | Ten languages | Go and C# | The current readers' languages |
| D9 | Tags `v1.x.y` | Tags `x.y.z`, `0.x` while every package is in development | The release mirror reads strict `x.y.z` tags; this repo is not a Go module |
| D10 | Root `opentelemetry/proto` | Root `immersivefusion/proto` | A bare `scenario.*` namespace would collide too easily |
| D11 | Its Go repo generates the OpenTelemetry types | `scenario-proto-go` reuses `go.opentelemetry.io/proto/otlp` | Avoids registering OpenTelemetry types twice in Go |
| D12 | `examples/` only | Also `conformance/` golden vectors | Pins the refusal rule and the digest across languages |
| D13 | No committed rulesets | Rulesets as JSON | Only reviewed commits are released |
| D14 | No custom checks | `tools/checks` | Makes the rules above true in code |
| D15 | `AGENTS.md` only in the Go repo | `AGENTS.md` here too, under CODEOWNERS | Agents work in both repos |
| D16 | `protoc` per file in docker | `buf generate` with local plugins in a pinned image | One generator config per language |
| D17 | No hand-written code | Reference decoders: Go in `scenario-proto-go`, C# in the NuGet package | One implementation of the refusal rule per language |
| D18 | CI and release in GitHub Actions | CI in Actions (no secrets); release in a private pipeline | The publishing credentials stay out of this repository |
