// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

// Command vectorgen writes the conformance vector files under
// conformance/vectors from one small object-store graph, so every variant
// differs from the base in exactly one place. With -check it writes
// nothing and fails if a committed vector differs from what it would
// write. The expectations live in conformance/manifest.json and are
// maintained by hand: this tool only writes bytes.
//
// Binary vectors are encoded field by field with protowire (no generated
// code), and stored as lowercase hex text.
package main

import (
	"bytes"
	"encoding/hex"
	"flag"
	"fmt"
	"math"
	"os"
	"path/filepath"
	"sort"
	"strings"

	"google.golang.org/protobuf/encoding/protowire"
)

func main() {
	out := flag.String("out", "../../conformance/vectors", "the vectors directory")
	check := flag.Bool("check", false, "compare instead of write; exit 1 on any difference")
	flag.Parse()

	files := vectors()
	names := make([]string, 0, len(files))
	for n := range files {
		names = append(names, n)
	}
	sort.Strings(names)

	bad := 0
	for _, n := range names {
		p := filepath.Join(*out, n)
		want := []byte(files[n])
		if *check {
			got, err := os.ReadFile(p)
			if err != nil || !bytes.Equal(got, want) {
				fmt.Fprintf(os.Stderr, "vectorgen: %s differs from the generator (run make conformance-vectors)\n", p)
				bad++
			}
			continue
		}
		if err := os.WriteFile(p, want, 0o644); err != nil {
			fmt.Fprintln(os.Stderr, err)
			os.Exit(1)
		}
	}
	if bad > 0 {
		os.Exit(1)
	}
	if !*check {
		fmt.Printf("vectorgen: wrote %d files to %s\n", len(names), *out)
	}
}

// vectors returns file name -> content.
func vectors() map[string]string {
	v := map[string]string{}

	// JSON.
	j := func(name string, r map[string]string) { v[name+".json"] = fill(jsonBase, r) }
	j("json-baseline-chaos-absent", nil)
	j("json-chaos-empty-object", map[string]string{"@TOP@": ",\n  \"chaos\": {}"})
	j("json-chaos-null", map[string]string{"@TOP@": ",\n  \"chaos\": null"})
	j("json-chaos-faults-empty-array", map[string]string{"@TOP@": ",\n  \"chaos\": { \"faults\": [] }"})
	j("json-chaos-name-empty-string", map[string]string{"@TOP@": ",\n  \"chaos\": { \"name\": \"\" }"})
	j("json-chaos-array", map[string]string{"@TOP@": ",\n  \"chaos\": []"})
	j("json-chaos-nonempty", map[string]string{"@TOP@": ",\n  \"chaos\": " + jsonChaos})
	j("json-duplicate-key-top-level", map[string]string{"@TOP@": ",\n  \"traffic\": { \"requestsPerSecond\": 1000 }"})
	j("json-duplicate-key-nested", map[string]string{"@SVC@": ",\n        \"id\": \"store-copy\""})
	j("json-unknown-field-at-depth", map[string]string{"@SVC@": ",\n        \"replicas\": 3"})
	j("json-banned-attribute-http-status", map[string]string{"@OPATTR@": jsonAttr("http.response.status_code", "200")})
	j("json-banned-attribute-grpc-status", map[string]string{"@CALLATTR@": jsonAttrAt(10, "rpc.grpc.status_code", "0")})
	j("json-banned-attribute-error-type", map[string]string{"@CALLATTR@": jsonAttrAt(10, "error.type", "503")})
	j("json-banned-attribute-exception-prefix", map[string]string{"@OPATTR@": jsonAttr("exception.message", "object store unavailable")})
	j("json-banned-attribute-otel-status-code", map[string]string{"@OPATTR@": jsonAttr("otel.status_code", "OK")})
	j("json-banned-attribute-otel-status-description", map[string]string{"@CALLATTR@": jsonAttrAt(10, "otel.status_description", "object store unavailable")})
	j("json-banned-attribute-graph-attributes", map[string]string{"@GRAPHATTR@": ",\n    \"attributes\": [\n      { \"key\": \"error.type\", \"value\": { \"stringValue\": \"503\" } }\n    ]"})
	j("json-banned-attribute-resource-attributes", map[string]string{"@RESATTR@": jsonAttrAt(12, "http.response.status_code", "503")})
	j("json-banned-key-nested-in-kvlist-is-data", map[string]string{"@OPATTR@": jsonKvlistAttr})
	j("json-chaos-graph-pin-only", map[string]string{"@TOP@": ",\n  \"chaos\": { \"graph\": {} }"})
	v["json-baseline-absent.json"] = strings.ReplaceAll(jsonNoBaseline, "@BASELINE@", "")
	v["json-baseline-null.json"] = strings.ReplaceAll(jsonNoBaseline, "@BASELINE@", "  \"baseline\": null,\n")

	// YAML.
	y := func(name string, r map[string]string) { v[name+".yaml"] = fill(yamlBase, r) }
	y("yaml-baseline-chaos-absent", nil)
	y("yaml-chaos-empty-object", map[string]string{"@TOP@": "chaos: {}\n"})
	y("yaml-chaos-null", map[string]string{"@TOP@": "chaos: null\n"})
	y("yaml-chaos-bare-key", map[string]string{"@TOP@": "chaos:\n"})
	y("yaml-chaos-nonempty", map[string]string{"@TOP@": yamlChaos})
	y("yaml-anchor-alias", map[string]string{"@LAT1@": "&latency ", "@LAT2@": "*latency"})
	y("yaml-merge-key", map[string]string{"@LAT1@": "&latency ", "@LAT2@": "{ <<: *latency, stddev: 0.020s }"})
	y("yaml-duplicate-key", map[string]string{"@TOP@": "traffic:\n  requestsPerSecond: 1000\n"})
	y("yaml-banned-attribute", map[string]string{"@OPATTR@": "\n            - key: exception.type\n              value: { stringValue: IndexUnavailable }"})
	y("yaml-explicit-tag", map[string]string{"@NAME@": "!!str object-store-example"})
	y("yaml-nonspecific-tag", map[string]string{"@NAME@": "! object-store-example"})
	y("yaml-multiple-documents", map[string]string{"@TOP@": "---\n{}\n"})
	y("yaml-plain-date-is-string", map[string]string{"@NAME@": "2001-02-03"})
	y("yaml-plain-underscore-digits-is-string", map[string]string{"@NAME@": "2_001"})
	y("yaml-plain-leading-zero-int-is-decimal", map[string]string{"@RETRIES@": "010"})
	v["yaml-baseline-null.yaml"] = "baseline:\n" + fill(yamlTraffic, nil)

	// Values, limits and spellings (review findings H1, M1 to M6, M8).
	ga := func(value string) map[string]string {
		return map[string]string{"@GRAPHATTR@": jsonGraphAttr(`{ "key": "k", "value": ` + value + ` }`)}
	}
	gkv := func(kv string) map[string]string { return map[string]string{"@GRAPHATTR@": jsonGraphAttr(kv)} }
	j("json-int64-number-above-2p53", ga(`{ "intValue": 9007199254740993 }`))
	j("json-int64-number-at-2p53", ga(`{ "intValue": 9007199254740992 }`))
	j("json-int64-string-above-2p53", ga(`{ "intValue": "9007199254740993" }`))
	j("json-duration-plus-sign", map[string]string{"@TIMEOUT@": `"+1s"`})
	j("json-duration-leading-dot", map[string]string{"@TIMEOUT@": `".5s"`})
	j("json-duration-trailing-dot", map[string]string{"@TIMEOUT@": `"1.s"`})
	j("json-duration-leading-zero", map[string]string{"@TIMEOUT@": `"01s"`})
	j("json-duration-negative", map[string]string{"@TIMEOUT@": `"-5s"`})
	j("json-duration-respelled", map[string]string{"@TIMEOUT@": `"1.5s"`})
	j("json-depth-64", ga(jsonNest(30, `{ "stringValue": "x" }`)))
	j("json-depth-65", ga(jsonNest(30, `{ "arrayValue": {} }`)))
	j("json-traffic-rps-negative", map[string]string{"@RPS@": "-5"})
	j("json-traffic-rps-nan", map[string]string{"@RPS@": `"NaN"`})
	j("json-operation-kind-client", map[string]string{"@KIND@": `"SPAN_KIND_CLIENT"`})
	j("json-operation-kind-unspecified", map[string]string{"@KIND@": `"SPAN_KIND_UNSPECIFIED"`})
	j("json-operation-kind-unknown-number", map[string]string{"@KIND@": "99"})
	j("json-attribute-key-strindex", gkv(`{ "key": "k", "keyStrindex": 5, "value": { "stringValue": "x" } }`))
	j("json-attribute-string-value-strindex", ga(`{ "stringValueStrindex": 3 }`))
	j("json-attribute-empty-key", gkv(`{ "key": "", "value": { "stringValue": "x" } }`))
	v["json-baseline-empty.json"] = "{ \"baseline\": {} }\n"
	v["json-byte-order-mark.json"] = "\ufeff" + fill(jsonBase, nil)
	j("json-invalid-utf8", map[string]string{"@JNAME@": "\"store-\xff\""})
	v["json-trailing-content.json"] = fill(jsonBase, nil) + "{}\n"
	j("json-chaos-empty-object-whitespace", map[string]string{"@TOP@": ",\n  \"chaos\": {\n  }"})
	j("json-chaos-escaped-key-empty", map[string]string{"@TOP@": ",\n  \"\\u0063haos\": {}"})
	j("json-chaos-escaped-key-nonempty", map[string]string{"@TOP@": ",\n  \"\\u0063haos\": { \"name\": \"x\" }"})
	j("json-duplicate-field-two-names", map[string]string{"@FROM@": `, "operation_id": "get-product"`})
	j("json-oneof-two-members", ga(`{ "stringValue": "s", "intValue": "1" }`))
	j("json-digest-double-1e21", ga(`{ "doubleValue": 1e21 }`))
	j("json-digest-double-negative-zero", ga(`{ "doubleValue": -0.0 }`))
	j("json-digest-bytes", ga(`{ "bytesValue": "aGVsbG8gd29ybGQ=" }`))
	j("json-digest-array-value", ga(`{ "arrayValue": { "values": [ { "stringValue": "a" }, { "intValue": "2" }, { "boolValue": true } ] } }`))
	j("json-digest-non-ascii-string", map[string]string{"@JNAME@": `"object-store-example é 日本 😀"`})
	j("json-digest-escaped-string", map[string]string{"@JNAME@": `"object-store-example \u00e9 \"q\" \\ \t \/"`})
	j("json-bytes-unpadded", ga(`{ "bytesValue": "aGk" }`))
	j("json-bytes-url-safe", ga(`{ "bytesValue": "-_8=" }`))
	j("json-int64-number-underflow", ga(`{ "intValue": 1e-400 }`))
	j("json-uint32-number-underflow", map[string]string{"@JRETRIES@": "1e-400"})
	j("json-duration-negative-zero", map[string]string{"@TIMEOUT@": `"-0s"`})
	j("json-duration-max", map[string]string{"@TIMEOUT@": `"315576000000.999999999s"`})

	yga := func(value string) map[string]string {
		return map[string]string{"@YGRAPHATTR@": "\n  attributes:\n    - key: k\n      value: " + value}
	}
	y("yaml-int64-number-above-2p53", yga("{ intValue: 9007199254740993 }"))
	y("yaml-int64-quoted-above-2p53", yga(`{ intValue: "9007199254740993" }`))
	y("yaml-depth-64", yga(yamlNest(30, "{ stringValue: x }")))
	y("yaml-depth-65", yga(yamlNest(30, "{ arrayValue: {} }")))
	y("yaml-traffic-rps-inf", map[string]string{"@YRPS@": ".inf"})
	v["yaml-directive-yaml.yaml"] = "%YAML 1.2\n---\n" + fill(yamlBase, nil)
	v["yaml-directive-tag.yaml"] = "%TAG !e! tag:example.com,2000:\n---\n" + fill(yamlBase, nil)
	v["yaml-empty.yaml"] = ""
	y("yaml-local-tag", map[string]string{"@NAME@": "!local object-store-example"})
	y("yaml-verbatim-tag", map[string]string{"@NAME@": "!<tag:yaml.org,2002:str> object-store-example"})
	y("yaml-tag-on-key", map[string]string{"@NKEYTAG@": "!!str "})
	y("yaml-tag-on-mapping", map[string]string{"@LAT1@": "!!map "})
	y("yaml-tag-on-sequence", map[string]string{"@ROOTSTAG@": " !!seq"})
	y("yaml-quoted-merge-key", map[string]string{"@TOP@": "\"<<\": {}\n"})
	y("yaml-octal-int", map[string]string{"@RETRIES@": "0o12"})
	y("yaml-hex-int", map[string]string{"@RETRIES@": "0xA"})
	y("yaml-float-leading-dot", yga("{ doubleValue: .5 }"))
	y("yaml-float-trailing-dot", yga("{ doubleValue: 1. }"))
	y("yaml-float-plus-sign", yga("{ doubleValue: +1.5 }"))
	y("yaml-float-inf", yga("{ doubleValue: .inf }"))
	y("yaml-float-nan", yga("{ doubleValue: .nan }"))
	y("yaml-plain-yes-is-string", yga("{ stringValue: yes }"))
	y("yaml-plain-on-is-string", yga("{ stringValue: on }"))
	y("yaml-plain-0b-is-string", yga("{ stringValue: 0b101 }"))
	y("yaml-nel-character", map[string]string{"@NAME@": "store\u0085example"})
	y("yaml-line-separator", map[string]string{"@NAME@": "\"store\u2028example\""})
	y("yaml-paragraph-separator-in-comment", map[string]string{"@TOP@": "# \u2029\n"})

	// Binary.
	base := appendBaseline(nil, false, "")
	emptyNamedChaos := protowire.AppendTag(nil, 3, protowire.BytesType)
	emptyNamedChaos = protowire.AppendBytes(emptyNamedChaos, strField(nil, 1, ""))
	emptyChaos := protowire.AppendTag(nil, 3, protowire.BytesType)
	emptyChaos = protowire.AppendVarint(emptyChaos, 0)
	fullChaos := protowire.AppendTag(nil, 3, protowire.BytesType)
	fullChaos = protowire.AppendBytes(fullChaos, chaosMsg())

	b := func(name string, parts ...[]byte) {
		v[name+".binpb.hex"] = hex.EncodeToString(bytes.Join(parts, nil)) + "\n"
	}
	b("binary-baseline-chaos-absent", base)
	b("binary-chaos-empty-once", base, emptyChaos)
	b("binary-chaos-empty-twice", base, emptyChaos, emptyChaos)
	b("binary-chaos-nonempty", base, fullChaos)
	b("binary-chaos-empty-then-nonempty", base, emptyChaos, fullChaos)
	b("binary-chaos-wrong-wire-type-varint", base, protowire.AppendVarint(protowire.AppendTag(nil, 3, protowire.VarintType), 0))
	b("binary-chaos-wrong-wire-type-fixed32", base, protowire.AppendFixed32(protowire.AppendTag(nil, 3, protowire.Fixed32Type), 0))
	b("binary-unknown-field-at-depth", appendBaseline(nil, true, ""))
	b("binary-unknown-field-top-level", base, protowire.AppendVarint(protowire.AppendTag(nil, 4, protowire.VarintType), 1))
	b("binary-banned-attribute", appendBaseline(nil, false, "error.type"))
	b("binary-truncated", base[:len(base)-3])
	b("binary-baseline-absent", appendTraffic(nil))
	b("binary-chaos-empty-message-nonzero-length", base, emptyNamedChaos)
	b("binary-baseline-empty", msgField(nil, 1, nil), appendTraffic(nil))
	b("binary-chaos-overlong-tag", base, []byte{0x9a, 0x00, 0x00})
	b("binary-chaos-overlong-length", base, []byte{0x1a, 0x80, 0x00})
	b("binary-chaos-group", base, []byte{0x1b, 0x1c})
	b("binary-chaos-fixed64", base, protowire.AppendFixed64(protowire.AppendTag(nil, 3, protowire.Fixed64Type), 0))
	b("binary-invalid-utf8-string", appendBaseline(nil, false, "", msgField(nil, 4, msgField(strField(nil, 1, "k"), 2, msgField(nil, 1, []byte{0xff})))))
	b("binary-depth-64", appendBaseline(nil, false, "", msgField(nil, 4, msgField(strField(nil, 1, "k"), 2, binaryNest(30, strField(nil, 1, "x"))))))
	b("binary-depth-65", appendBaseline(nil, false, "", msgField(nil, 4, msgField(strField(nil, 1, "k"), 2, binaryNest(30, msgField(nil, 5, nil))))))
	// A second service whose operation has kind 99.
	b("binary-operation-kind-unknown", appendBaseline(nil, false, "", msgField(nil, 2, msgField(strField(nil, 1, "x"), 3, varintField(strField(nil, 1, "o"), 2, 99)))))
	// A second call whose timeout is 1s plus 1e9 ns, and one past the range.
	b("binary-duration-not-normalized", appendBaseline(nil, false, "", msgField(nil, 3, msgField(strField(nil, 1, "c"), 5, duration(1, 1_000_000_000)))))
	b("binary-duration-out-of-range", appendBaseline(nil, false, "", msgField(nil, 3, msgField(strField(nil, 1, "c"), 5, duration(315576000001, 0)))))
	return v
}

// defaults holds the value of a placeholder a vector does not set; any
// other unset placeholder becomes "".
var defaults = map[string]string{
	"@LAT2@":     "{ mean: 0.025s, stddev: 0.008s }",
	"@NAME@":     "object-store-example",
	"@RETRIES@":  "2",
	"@JNAME@":    `"object-store-example"`,
	"@KIND@":     `"SPAN_KIND_SERVER"`,
	"@TIMEOUT@":  `"2s"`,
	"@RPS@":      "10",
	"@JRETRIES@": "2",
	"@YRPS@":     "10",
}

// fill replaces every placeholder.
func fill(tmpl string, r map[string]string) string {
	for _, k := range []string{"@TOP@", "@SVC@", "@GRAPHATTR@", "@YGRAPHATTR@", "@RESATTR@", "@OPATTR@", "@CALLATTR@", "@LAT1@", "@LAT2@",
		"@NAME@", "@NKEYTAG@", "@RETRIES@", "@JNAME@", "@KIND@", "@TIMEOUT@", "@RPS@", "@YRPS@", "@FROM@", "@ROOTSTAG@", "@JRETRIES@"} {
		val, ok := r[k]
		if !ok {
			val = defaults[k]
		}
		tmpl = strings.ReplaceAll(tmpl, k, val)
	}
	return tmpl
}

func jsonAttr(key, val string) string { return jsonAttrAt(14, key, val) }

// jsonGraphAttr is a Graph.attributes list holding one attribute.
func jsonGraphAttr(kv string) string {
	return ",\n    \"attributes\": [\n      " + kv + "\n    ]"
}

// jsonNest wraps inner in n array values: Payload(1), Graph(2), KeyValue(3)
// and AnyValue(4) put the innermost AnyValue at message level 4+2n.
func jsonNest(n int, inner string) string {
	return strings.Repeat(`{ "arrayValue": { "values": [ `, n) + inner + strings.Repeat(` ] } }`, n)
}

// yamlNest is jsonNest in YAML flow style.
func yamlNest(n int, inner string) string {
	return strings.Repeat("{ arrayValue: { values: [ ", n) + inner + strings.Repeat(" ] } }", n)
}

// binaryNest is jsonNest in binary: AnyValue{array_value=5:
// ArrayValue{values=1: inner}}, n times, around the AnyValue bytes inner.
func binaryNest(n int, inner []byte) []byte {
	for i := 0; i < n; i++ {
		inner = msgField(nil, 5, msgField(nil, 1, inner))
	}
	return inner
}

func jsonAttrAt(indent int, key, val string) string {
	return fmt.Sprintf(",\n%s{ \"key\": %q, \"value\": { \"stringValue\": %q } }", strings.Repeat(" ", indent), key, val)
}

const jsonBase = `{
  "baseline": {
    "name": @JNAME@@GRAPHATTR@,
    "services": [
      {
        "id": "web",
        "resource": {
          "attributes": [
            { "key": "service.name", "value": { "stringValue": "storefront-web" } }@RESATTR@
          ]
        },
        "operations": [
          {
            "id": "get-product",
            "kind": @KIND@,
            "attributes": [
              { "key": "http.route", "value": { "stringValue": "/products/{id}" } }@OPATTR@
            ],
            "latency": { "mean": "0.040s", "stddev": "0.010s" }
          }
        ]
      },
      {
        "id": "store"@SVC@,
        "resource": {
          "attributes": [
            { "key": "service.name", "value": { "stringValue": "object-store" } }
          ]
        },
        "operations": [
          {
            "id": "get-object",
            "kind": "SPAN_KIND_SERVER",
            "attributes": [
              { "key": "http.route", "value": { "stringValue": "/{bucket}/{key}" } }
            ],
            "latency": { "mean": "0.025s", "stddev": "0.008s" }
          }
        ]
      }
    ],
    "calls": [
      {
        "id": "web-get-object",
        "from": { "serviceId": "web", "operationId": "get-product"@FROM@ },
        "to": { "serviceId": "store", "operationId": "get-object" },
        "attributes": [
          { "key": "server.address", "value": { "stringValue": "objects.example.com" } }@CALLATTR@
        ],
        "timeout": @TIMEOUT@,
        "retries": @JRETRIES@
      }
    ]
  },
  "traffic": {
    "requestsPerSecond": @RPS@,
    "roots": [
      { "operation": { "serviceId": "web", "operationId": "get-product" }, "weight": 1 }
    ],
    "duration": "600s"
  }@TOP@
}
`

// jsonKvlistAttr is an operation attribute whose kvlist value holds the key
// error.type. The ban covers attribute keys, not keys inside a value.
const jsonKvlistAttr = `,
              { "key": "app.labels", "value": { "kvlistValue": { "values": [ { "key": "error.type", "value": { "stringValue": "none" } } ] } } }`

// jsonNoBaseline is the payload without its baseline graph.
const jsonNoBaseline = `{
@BASELINE@  "traffic": {
    "requestsPerSecond": 10,
    "roots": [
      { "operation": { "serviceId": "web", "operationId": "get-product" }, "weight": 1 }
    ],
    "duration": "600s"
  }
}
`

const jsonChaos = `{
    "name": "object-store-outage",
    "sources": [
      { "url": "https://example.com/postmortems/object-store-outage", "locator": "What happened" }
    ],
    "faults": [
      {
        "target": { "callId": "web-get-object" },
        "statusCode": "STATUS_CODE_ERROR",
        "attributes": [
          { "key": "error.type", "value": { "stringValue": "503" } }
        ],
        "httpStatuses": [ { "httpStatusCode": 503, "weight": 100 } ],
        "addedLatency": "4s",
        "reason": "object store unavailable"
      }
    ]
  }`

const yamlBase = `baseline:
  @NKEYTAG@name: @NAME@@YGRAPHATTR@
  services:
    - id: web
      resource:
        attributes:
          - key: service.name
            value: { stringValue: storefront-web }
      operations:
        - id: get-product
          kind: SPAN_KIND_SERVER
          attributes:
            - key: http.route
              value: { stringValue: "/products/{id}" }@OPATTR@
          latency: @LAT1@{ mean: 0.040s, stddev: 0.010s }
    - id: store
      resource:
        attributes:
          - key: service.name
            value: { stringValue: object-store }
      operations:
        - id: get-object
          kind: SPAN_KIND_SERVER
          attributes:
            - key: http.route
              value: { stringValue: "/{bucket}/{key}" }
          latency: @LAT2@
  calls:
    - id: web-get-object
      from: { serviceId: web, operationId: get-product }
      to: { serviceId: store, operationId: get-object }
      attributes:
        - key: server.address
          value: { stringValue: objects.example.com }
      timeout: 2s
      retries: @RETRIES@
` + yamlTraffic + "@TOP@"

const yamlTraffic = `traffic:
  requestsPerSecond: @YRPS@
  roots:@ROOTSTAG@
    - operation: { serviceId: web, operationId: get-product }
      weight: 1
  duration: 600s
`

const yamlChaos = `chaos:
  name: object-store-outage
  sources:
    - url: https://example.com/postmortems/object-store-outage
      locator: What happened
  faults:
    - target: { callId: web-get-object }
      statusCode: STATUS_CODE_ERROR
      attributes:
        - key: error.type
          value: { stringValue: "503" }
      httpStatuses:
        - { httpStatusCode: 503, weight: 100 }
      addedLatency: 4s
      reason: object store unavailable
`

// Field numbers, from the committed protos and OpenTelemetry v1.11.1.
const (
	spanKindServer  = 2 // opentelemetry.proto.trace.v1.Span.SpanKind
	statusCodeError = 2 // opentelemetry.proto.trace.v1.Status.StatusCode
)

func msgField(b []byte, num protowire.Number, m []byte) []byte {
	b = protowire.AppendTag(b, num, protowire.BytesType)
	return protowire.AppendBytes(b, m)
}

func strField(b []byte, num protowire.Number, s string) []byte {
	b = protowire.AppendTag(b, num, protowire.BytesType)
	return protowire.AppendString(b, s)
}

func varintField(b []byte, num protowire.Number, x uint64) []byte {
	b = protowire.AppendTag(b, num, protowire.VarintType)
	return protowire.AppendVarint(b, x)
}

// keyValue encodes opentelemetry.proto.common.v1.KeyValue{key=1, value=2}
// with AnyValue{string_value=1}.
func keyValue(k, val string) []byte {
	return msgField(strField(nil, 1, k), 2, strField(nil, 1, val))
}

// duration encodes google.protobuf.Duration{seconds=1, nanos=2}.
func duration(sec int64, nanos int32) []byte {
	var b []byte
	if sec != 0 {
		b = varintField(b, 1, uint64(sec))
	}
	if nanos != 0 {
		b = varintField(b, 2, uint64(nanos))
	}
	return b
}

func latency(meanMs, stddevMs int32) []byte {
	b := msgField(nil, 1, duration(0, meanMs*1_000_000))
	return msgField(b, 2, duration(0, stddevMs*1_000_000))
}

func opRef(svc, op string) []byte {
	return strField(strField(nil, 1, svc), 2, op)
}

// operation encodes Operation{id=1, kind=2, attributes=3, latency=4}.
func operation(id, route string, meanMs, stddevMs int32, extraKey string) []byte {
	b := strField(nil, 1, id)
	b = varintField(b, 2, spanKindServer)
	b = msgField(b, 3, keyValue("http.route", route))
	if extraKey != "" {
		b = msgField(b, 3, keyValue(extraKey, "503"))
	}
	return msgField(b, 4, latency(meanMs, stddevMs))
}

// service encodes Service{id=1, resource=2, operations=3}; Resource is
// {attributes=1}.
func service(id, name string, op []byte, unknown bool) []byte {
	b := strField(nil, 1, id)
	b = msgField(b, 2, msgField(nil, 1, keyValue("service.name", name)))
	b = msgField(b, 3, op)
	if unknown {
		b = varintField(b, 99, 3)
	}
	return b
}

// appendBaseline encodes Payload fields 1 (Graph) and 2 (Traffic) for the
// same graph as the JSON and YAML vectors.
// Any extra bytes are appended to the Graph as further fields.
func appendBaseline(b []byte, unknownAtDepth bool, bannedKey string, graphExtra ...[]byte) []byte {
	g := strField(nil, 1, "object-store-example")
	g = msgField(g, 2, service("web", "storefront-web", operation("get-product", "/products/{id}", 40, 10, bannedKey), false))
	g = msgField(g, 2, service("store", "object-store", operation("get-object", "/{bucket}/{key}", 25, 8, ""), unknownAtDepth))
	// Call{id=1, from=2, to=3, attributes=4, timeout=5, retries=6}.
	c := strField(nil, 1, "web-get-object")
	c = msgField(c, 2, opRef("web", "get-product"))
	c = msgField(c, 3, opRef("store", "get-object"))
	c = msgField(c, 4, keyValue("server.address", "objects.example.com"))
	c = msgField(c, 5, duration(2, 0))
	c = varintField(c, 6, 2)
	g = msgField(g, 3, c)
	for _, x := range graphExtra {
		g = append(g, x...)
	}
	b = msgField(b, 1, g)
	return appendTraffic(b)
}

// appendTraffic encodes Payload field 2 (Traffic).
func appendTraffic(b []byte) []byte {
	// Traffic{requests_per_second=1 (double), roots=2, duration=3};
	// WeightedRoot{operation=1, weight=2}.
	t := protowire.AppendTag(nil, 1, protowire.Fixed64Type)
	t = protowire.AppendFixed64(t, math.Float64bits(10))
	t = msgField(t, 2, varintField(msgField(nil, 1, opRef("web", "get-product")), 2, 1))
	t = msgField(t, 3, duration(600, 0))
	return msgField(b, 2, t)
}

// chaosMsg encodes the example Chaos: Chaos{name=1, sources=3, faults=4},
// SourceRef{url=1, locator=2}, Fault{target=1, status_code=2,
// attributes=4, http_statuses=9, reason=12, added_latency=13},
// Target{call_id=2}, WeightedStatus{http_status_code=1, weight=2}.
func chaosMsg() []byte {
	c := strField(nil, 1, "object-store-outage")
	c = msgField(c, 3, strField(strField(nil, 1, "https://example.com/postmortems/object-store-outage"), 2, "What happened"))
	f := msgField(nil, 1, strField(nil, 2, "web-get-object"))
	f = varintField(f, 2, statusCodeError)
	f = msgField(f, 4, keyValue("error.type", "503"))
	f = msgField(f, 9, varintField(varintField(nil, 1, 503), 2, 100))
	f = strField(f, 12, "object store unavailable")
	f = msgField(f, 13, duration(4, 0))
	return msgField(c, 4, f)
}
