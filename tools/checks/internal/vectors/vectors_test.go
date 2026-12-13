// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

package vectors

import (
	"os"
	"path/filepath"
	"strings"
	"testing"

	"google.golang.org/protobuf/encoding/protowire"
)

func tag(num protowire.Number, typ protowire.Type) []byte { return protowire.AppendTag(nil, num, typ) }

func bytesField(num protowire.Number, payload []byte) []byte {
	return protowire.AppendBytes(tag(num, protowire.BytesType), payload)
}

func join(parts ...[]byte) []byte {
	var out []byte
	for _, p := range parts {
		out = append(out, p...)
	}
	return out
}

var graph = bytesField(1, bytesField(1, []byte("object-store-example")))

func TestCheckBinary(t *testing.T) {
	empty3 := bytesField(3, nil)
	full3 := bytesField(3, bytesField(1, []byte("x")))
	cases := []struct {
		name           string
		in             []byte
		both, baseline bool
	}{
		{"absent", graph, false, false},
		{"empty once", join(graph, empty3), false, false},
		{"empty twice", join(graph, empty3, empty3), true, false},
		{"non-empty", join(graph, full3), false, true},
		{"empty then non-empty", join(graph, empty3, full3), true, false},
		{"varint 3", join(graph, protowire.AppendVarint(tag(3, protowire.VarintType), 0)), true, false},
		{"fixed32 3", join(graph, protowire.AppendFixed32(tag(3, protowire.Fixed32Type), 0)), true, false},
		{"unknown 4", join(graph, protowire.AppendVarint(tag(4, protowire.VarintType), 1)), true, false},
		{"truncated", graph[:len(graph)-2], true, false},
		{"field 1 varint", protowire.AppendVarint(tag(1, protowire.VarintType), 1), true, false},
		{"no baseline", bytesField(2, nil), true, false},
		{"empty baseline", bytesField(1, nil), false, false},
	}
	for _, c := range cases {
		sc := checkBinary(c.in)
		if (sc.bothRefuse != "") != c.both || (sc.baselineRefuse != "") != c.baseline {
			t.Errorf("%s: got %+v", c.name, sc)
		}
	}
}

func TestCheckJSON(t *testing.T) {
	base := `"baseline": {"name": "g", "services": [{"id": "a", "operations": [{"id": "o", "attributes": [{"key": "http.route", "value": {"stringValue": "/"}}]}]}]}`
	cases := []struct {
		name           string
		in             string
		both, baseline bool
	}{
		{"absent", `{` + base + `}`, false, false},
		{"empty object", `{` + base + `, "chaos": {}}`, false, false},
		{"empty object spaced", `{` + base + `, "chaos": { }}`, false, false},
		{"null", `{` + base + `, "chaos": null}`, true, false},
		{"faults empty", `{` + base + `, "chaos": {"faults": []}}`, true, false},
		{"name empty", `{` + base + `, "chaos": {"name": ""}}`, true, false},
		{"array", `{` + base + `, "chaos": []}`, true, false},
		{"non-empty", `{` + base + `, "chaos": {"name": "x"}}`, false, true},
		{"pin with presence", `{` + base + `, "chaos": {"graph": {}}}`, false, true},
		{"dup top", `{` + base + `, "traffic": {}, "traffic": {}}`, true, false},
		{"dup nested", `{"baseline": {"name": "a", "name": "b"}}`, true, false},
		{"unknown top", `{` + base + `, "extra": 1}`, true, false},
		{"banned", `{"baseline": {"attributes": [{"key": "error.type", "value": {}}]}}`, true, false},
		{"banned prefix", `{"baseline": {"attributes": [{"key": "exception.stacktrace", "value": {}}]}}`, true, false},
		{"near miss", `{"baseline": {"attributes": [{"key": "exceptional", "value": {}}]}}`, false, false},
		{"banned in chaos is fine", `{` + base + `, "chaos": {"faults": [{"attributes": [{"key": "error.type"}]}]}}`, false, true},
		{"trailing data", `{` + base + `} {}`, true, false},
		{"no baseline", `{"traffic": {}}`, true, false},
		{"null baseline", `{"baseline": null}`, true, false},
		{"status key", `{"baseline": {"attributes": [{"key": "otel.status_code", "value": {}}]}}`, true, false},
		{"banned key inside a kvlist is data", `{"baseline": {"attributes": [{"key": "app.labels", "value": {"kvlistValue": {"values": [{"key": "error.type"}]}}}]}}`, false, false},
	}
	for _, c := range cases {
		sc := checkJSON([]byte(c.in))
		if (sc.bothRefuse != "") != c.both || (sc.baselineRefuse != "") != c.baseline {
			t.Errorf("%s: got %+v", c.name, sc)
		}
	}
}

func TestCheckYAML(t *testing.T) {
	base := "baseline:\n  name: g\n  services:\n    - id: a\n      operations:\n        - id: o\n          attributes:\n            - key: http.route\n              value: { stringValue: / }\ntraffic:\n  requestsPerSecond: 1\n"
	cases := []struct {
		name           string
		in             string
		both, baseline bool
	}{
		{"absent", base, false, false},
		{"empty", base + "chaos: {}\n", false, false},
		{"null", base + "chaos: null\n", true, false},
		{"tilde", base + "chaos: ~\n", true, false},
		{"bare at end", base + "chaos:\n", true, false},
		{"bare then top key", "chaos:\n" + base, true, false},
		{"block", base + "chaos:\n  name: x\n", false, true},
		{"flow", base + "chaos: { name: x }\n", false, true},
		{"anchor", strings.Replace(base, "value: {", "value: &v {", 1), true, false},
		{"alias", base + "x: *v\n", true, false},
		{"merge", base + "y: { <<: {a: 1} }\n", true, false},
		{"dup", base + "traffic:\n  requestsPerSecond: 2\n", true, false},
		{"banned", strings.Replace(base, "http.route", "rpc.grpc.status_code", 1), true, false},
		{"url with ampersand", strings.Replace(base, "stringValue: /", `stringValue: "/a?b=1&c=2"`, 1), false, false},
		{"explicit tag", strings.Replace(base, "name: g", "name: !!str g", 1), true, false},
		{"non-specific tag", strings.Replace(base, "name: g", "name: ! g", 1), true, false},
		{"leading document marker", "---\n" + base, false, false},
		{"second document", base + "---\n{}\n", true, false},
		{"no baseline", "traffic:\n  requestsPerSecond: 1\n", true, false},
		{"bare baseline", "baseline:\ntraffic:\n  requestsPerSecond: 1\n", true, false},
		{"directive", "%YAML 1.2\n---\n" + base, true, false},
		{"NEL", strings.Replace(base, "name: g", "name: g\u0085h", 1), true, false},
		{"paragraph separator in a comment", base + "# \u2029\n", true, false},
		{"directive after a comment", "# c\n\n%TAG !e! tag:example.com,2000:\n---\n" + base, true, false},
		{"percent inside a value", strings.Replace(base, "stringValue: /", `stringValue: "%2F"`, 1), false, false},
	}
	for _, c := range cases {
		sc := checkYAML([]byte(c.in))
		if (sc.bothRefuse != "") != c.both || (sc.baselineRefuse != "") != c.baseline {
			t.Errorf("%s: got %+v", c.name, sc)
		}
	}
}

func TestDecodeHex(t *testing.T) {
	if b, err := DecodeHex([]byte("0a 0b\n")); err != nil || len(b) != 2 {
		t.Fatalf("got %x, %v", b, err)
	}
	if _, err := DecodeHex([]byte("0A0B")); err == nil {
		t.Fatal("uppercase must fail")
	}
	if _, err := DecodeHex([]byte("0a0")); err == nil {
		t.Fatal("odd length must fail")
	}
}

func TestBannedBaselineKey(t *testing.T) {
	for k, want := range map[string]bool{
		"http.response.status_code": true, "rpc.grpc.status_code": true, "error.type": true,
		"exception.type": true, "exception.message": true, "exception.stacktrace": true,
		"otel.status_code": true, "otel.status_description": true,
		"http.route": false, "exception": false, "exceptions.count": false, "error.message": false, "otel.scope.name": false,
	} {
		if BannedBaselineKey(k) != want {
			t.Errorf("%s: want %v", k, want)
		}
	}
}

func writeFixture(t *testing.T, manifest string, files map[string]string) string {
	t.Helper()
	root := t.TempDir()
	if err := os.MkdirAll(filepath.Join(root, "vectors"), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(filepath.Join(root, "manifest.json"), []byte(manifest), 0o644); err != nil {
		t.Fatal(err)
	}
	for n, c := range files {
		if err := os.WriteFile(filepath.Join(root, "vectors", n), []byte(c), 0o644); err != nil {
			t.Fatal(err)
		}
	}
	return root
}

const okVector = `{"name":"json-a","file":"vectors/json-a.json","format":"json","subject":"payload","expect":{"go_baseline_strict":"accept","csharp_decode_strict":"accept"},"refusal":null,"graph_sha256":"0000000000000000000000000000000000000000000000000000000000000000"}`

func validateFixture(t *testing.T, manifest string, files map[string]string) []string {
	t.Helper()
	root := writeFixture(t, manifest, files)
	m, err := Load(filepath.Join(root, "manifest.json"))
	if err != nil {
		return []string{err.Error()}
	}
	return Validate(m, root)
}

func wantErr(t *testing.T, errs []string, substr string) {
	t.Helper()
	for _, e := range errs {
		if strings.Contains(e, substr) {
			return
		}
	}
	t.Fatalf("want an error containing %q, got %v", substr, errs)
}

func TestValidateGood(t *testing.T) {
	errs := validateFixture(t, `{"vectors":[`+okVector+`]}`, map[string]string{"json-a.json": `{"baseline":{}}`})
	if len(errs) != 0 {
		t.Fatal(errs)
	}
}

func TestValidateUnknownManifestKey(t *testing.T) {
	errs := validateFixture(t, `{"vectors":[`+strings.Replace(okVector, `"subject"`, `"extra":1,"subject"`, 1)+`]}`, map[string]string{"json-a.json": `{}`})
	wantErr(t, errs, "unknown field")
}

func TestValidateWrongFile(t *testing.T) {
	errs := validateFixture(t, `{"vectors":[`+strings.Replace(okVector, "vectors/json-a.json", "vectors/other.json", 1)+`]}`, map[string]string{"json-a.json": `{}`})
	wantErr(t, errs, `want "vectors/json-a.json"`)
}

func TestValidateOrphan(t *testing.T) {
	errs := validateFixture(t, `{"vectors":[`+okVector+`]}`, map[string]string{"json-a.json": `{}`, "json-b.json": `{}`})
	wantErr(t, errs, "json-b.json is not listed")
}

func TestValidateRefusalReason(t *testing.T) {
	v := strings.Replace(okVector, `"go_baseline_strict":"accept"`, `"go_baseline_strict":"refuse"`, 1)
	errs := validateFixture(t, `{"vectors":[`+v+`]}`, map[string]string{"json-a.json": `{}`})
	wantErr(t, errs, "needs a refusal reason")
	v2 := strings.Replace(okVector, `"refusal":null`, `"refusal":"x"`, 1)
	errs = validateFixture(t, `{"vectors":[`+v2+`]}`, map[string]string{"json-a.json": `{}`})
	wantErr(t, errs, "refusal must be null")
}

func TestValidateSelfCheckDisagrees(t *testing.T) {
	errs := validateFixture(t, `{"vectors":[`+okVector+`]}`, map[string]string{"json-a.json": `{"baseline":{},"chaos":null}`})
	wantErr(t, errs, "self-check sees a refusal")
	errs = validateFixture(t, `{"vectors":[`+okVector+`]}`, map[string]string{"json-a.json": `{"baseline":{},"chaos":{"name":"x"}}`})
	wantErr(t, errs, "baseline refusal")
}

func TestValidateDigestRequiredOnAGoAccept(t *testing.T) {
	v := strings.Replace(okVector, `"graph_sha256":"0000000000000000000000000000000000000000000000000000000000000000"`, `"graph_sha256":null`, 1)
	errs := validateFixture(t, `{"vectors":[`+v+`]}`, map[string]string{"json-a.json": `{"baseline":{}}`})
	wantErr(t, errs, "needs graph_sha256")
}

func TestValidateDigestShape(t *testing.T) {
	v := strings.Replace(okVector, `"graph_sha256":"0000000000000000000000000000000000000000000000000000000000000000"`, `"graph_sha256":"ABC"`, 1)
	errs := validateFixture(t, `{"vectors":[`+v+`]}`, map[string]string{"json-a.json": `{}`})
	wantErr(t, errs, "64 lowercase hex")
}

// TestCommittedManifest validates the repo's own conformance/manifest.json,
// so `go test` alone catches a broken vector set.
func TestCommittedManifest(t *testing.T) {
	root := filepath.Join("..", "..", "..", "..", "conformance")
	path := filepath.Join(root, "manifest.json")
	if _, err := os.Stat(path); err != nil {
		t.Skip("no committed manifest next to this module")
	}
	m, err := Load(path)
	if err != nil {
		t.Fatal(err)
	}
	if errs := Validate(m, root); len(errs) != 0 {
		t.Fatal(strings.Join(errs, "\n"))
	}
}
