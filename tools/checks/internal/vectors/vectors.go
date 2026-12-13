// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

// Package vectors validates conformance/manifest.json and runs a one-way
// self-check of each vector against the parts of the refusal rule that can
// be seen without a schema: a missing baseline graph, the binary field-3
// rule, duplicate JSON keys, the empty-chaos spellings, YAML anchors,
// aliases, merge keys, tags and extra documents, and the baseline
// attribute-key ban. When the self-check sees a refusal,
// the manifest must expect a refusal. It never proves an accept: that is
// the reference decoders' job.
package vectors

import (
	"bytes"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"regexp"
	"sort"
	"strings"

	"google.golang.org/protobuf/encoding/protowire"
)

// Decoder keys in Expect, and their allowed values.
const (
	Accept = "accept"
	Refuse = "refuse"
)

// Manifest is conformance/manifest.json.
type Manifest struct {
	Vectors []Vector `json:"vectors"`
}

// Vector is one golden vector.
type Vector struct {
	Name        string  `json:"name"`
	File        string  `json:"file"`
	Format      string  `json:"format"`
	Subject     string  `json:"subject"`
	Expect      Expect  `json:"expect"`
	Refusal     *string `json:"refusal"`
	GraphSHA256 *string `json:"graph_sha256"`
}

// Expect is the expected result per reference decoder.
type Expect struct {
	GoBaselineStrict   string `json:"go_baseline_strict"`
	CSharpDecodeStrict string `json:"csharp_decode_strict"`
}

var (
	nameRe   = regexp.MustCompile(`^[a-z0-9][a-z0-9-]*$`)
	sha256Re = regexp.MustCompile(`^[0-9a-f]{64}$`)
	extFor   = map[string]string{"json": ".json", "yaml": ".yaml", "binary": ".binpb.hex"}
)

// BannedBaselineKey reports whether an attribute key is banned in the
// baseline half (docs/specification.md, "The baseline attribute ban").
func BannedBaselineKey(k string) bool {
	switch k {
	case "http.response.status_code", "rpc.grpc.status_code", "error.type",
		"otel.status_code", "otel.status_description":
		return true
	}
	return strings.HasPrefix(k, "exception.")
}

// Load parses a manifest strictly: unknown keys and trailing data fail.
func Load(path string) (*Manifest, error) {
	b, err := os.ReadFile(path)
	if err != nil {
		return nil, err
	}
	if err := noDuplicateKeys(b); err != nil {
		return nil, fmt.Errorf("%s: %w", path, err)
	}
	dec := json.NewDecoder(bytes.NewReader(b))
	dec.DisallowUnknownFields()
	var m Manifest
	if err := dec.Decode(&m); err != nil {
		return nil, fmt.Errorf("%s: %w", path, err)
	}
	if _, err := dec.Token(); err != io.EOF {
		return nil, fmt.Errorf("%s: trailing data after the manifest", path)
	}
	return &m, nil
}

// Validate checks the manifest shape, that each file exists and matches
// its format, that no vector file is unlisted, and runs the self-check.
// root is the conformance directory.
func Validate(m *Manifest, root string) []string {
	var errs []string
	add := func(format string, a ...any) { errs = append(errs, fmt.Sprintf(format, a...)) }
	if len(m.Vectors) == 0 {
		add("manifest: no vectors")
	}
	seen := map[string]bool{}
	listed := map[string]bool{}
	for i, v := range m.Vectors {
		at := fmt.Sprintf("vectors[%d] %q", i, v.Name)
		if !nameRe.MatchString(v.Name) {
			add("%s: name must match %s", at, nameRe)
		}
		if seen[v.Name] {
			add("%s: duplicate name", at)
		}
		seen[v.Name] = true
		ext, ok := extFor[v.Format]
		if !ok {
			add("%s: format must be json, yaml or binary", at)
		} else if want := "vectors/" + v.Name + ext; v.File != want {
			add("%s: file is %q, want %q", at, v.File, want)
		}
		listed[v.File] = true
		if v.Subject != "payload" {
			add("%s: subject must be \"payload\"", at)
		}
		for k, e := range map[string]string{"go_baseline_strict": v.Expect.GoBaselineStrict, "csharp_decode_strict": v.Expect.CSharpDecodeStrict} {
			if e != Accept && e != Refuse {
				add("%s: expect.%s must be accept or refuse", at, k)
			}
		}
		anyRefuse := v.Expect.GoBaselineStrict == Refuse || v.Expect.CSharpDecodeStrict == Refuse
		bothRefuse := v.Expect.GoBaselineStrict == Refuse && v.Expect.CSharpDecodeStrict == Refuse
		switch {
		case anyRefuse && (v.Refusal == nil || strings.TrimSpace(*v.Refusal) == ""):
			add("%s: a vector that some decoder refuses needs a refusal reason", at)
		case !anyRefuse && v.Refusal != nil:
			add("%s: refusal must be null when every decoder accepts", at)
		}
		if v.Expect.GoBaselineStrict == Accept && v.GraphSHA256 == nil {
			add("%s: a vector go_baseline_strict accepts needs graph_sha256 (make conformance-update)", at)
		}
		if v.GraphSHA256 != nil {
			if !sha256Re.MatchString(*v.GraphSHA256) {
				add("%s: graph_sha256 must be null or 64 lowercase hex digits", at)
			}
			if bothRefuse {
				add("%s: a vector every decoder refuses has no digest (the digest is computed only after a strict decode)", at)
			}
		}
		if !ok {
			continue
		}
		data, err := os.ReadFile(filepath.Join(root, filepath.FromSlash(v.File)))
		if err != nil {
			add("%s: %v", at, err)
			continue
		}
		var sc selfCheck
		switch v.Format {
		case "binary":
			raw, err := DecodeHex(data)
			if err != nil {
				add("%s: %v", at, err)
				continue
			}
			sc = checkBinary(raw)
		case "json":
			sc = checkJSON(data)
		case "yaml":
			sc = checkYAML(data)
		}
		if sc.bothRefuse != "" && !bothRefuse {
			add("%s: the self-check sees a refusal for every decoder (%s) but the manifest expects an accept", at, sc.bothRefuse)
		}
		if sc.baselineRefuse != "" && v.Expect.GoBaselineStrict != Refuse {
			add("%s: the self-check sees a baseline refusal (%s) but go_baseline_strict expects accept", at, sc.baselineRefuse)
		}
	}
	// Every vector file is listed.
	entries, err := os.ReadDir(filepath.Join(root, "vectors"))
	if err != nil {
		add("vectors directory: %v", err)
	}
	var orphans []string
	for _, e := range entries {
		if !listed["vectors/"+e.Name()] {
			orphans = append(orphans, e.Name())
		}
	}
	sort.Strings(orphans)
	for _, o := range orphans {
		add("vectors/%s is not listed in the manifest", o)
	}
	return errs
}

// DecodeHex reads a binary vector: lowercase hex digits, with ASCII
// whitespace ignored.
func DecodeHex(data []byte) ([]byte, error) {
	var clean []byte
	for _, c := range data {
		switch {
		case c == ' ' || c == '\t' || c == '\n' || c == '\r':
		case (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'):
			clean = append(clean, c)
		default:
			return nil, fmt.Errorf("binary vector: %q is not a lowercase hex digit", c)
		}
	}
	out := make([]byte, hex.DecodedLen(len(clean)))
	if _, err := hex.Decode(out, clean); err != nil {
		return nil, fmt.Errorf("binary vector: %w", err)
	}
	return out, nil
}

// selfCheck carries what a schema-free reading can prove. Empty strings
// mean "no claim".
type selfCheck struct {
	bothRefuse     string // every strict decoder must refuse
	baselineRefuse string // the baseline-only decoder must refuse
}

// checkBinary applies the top-level part of the binary rule: field 1 (the
// baseline graph) must be present; field 3 may appear at most once, only as
// wire type 2; for the baseline reader it must also have length 0. Fields
// other than 1, 2 and 3 are unknown.
func checkBinary(b []byte) selfCheck {
	field1 := false
	field3 := 0
	nonEmpty := false
	for len(b) > 0 {
		num, typ, n := protowire.ConsumeTag(b)
		if n < 0 {
			return selfCheck{bothRefuse: "malformed tag"}
		}
		b = b[n:]
		m := protowire.ConsumeFieldValue(num, typ, b)
		if m < 0 {
			return selfCheck{bothRefuse: "malformed or truncated field"}
		}
		switch num {
		case 1, 2:
			if typ != protowire.BytesType {
				return selfCheck{bothRefuse: fmt.Sprintf("field %d has wire type %d", num, typ)}
			}
			field1 = field1 || num == 1
		case 3:
			field3++
			if typ != protowire.BytesType {
				return selfCheck{bothRefuse: fmt.Sprintf("field 3 has wire type %d", typ)}
			}
			if v, k := protowire.ConsumeBytes(b); k > 0 && len(v) > 0 {
				nonEmpty = true
			}
		default:
			return selfCheck{bothRefuse: fmt.Sprintf("unknown top-level field %d", num)}
		}
		b = b[m:]
	}
	switch {
	case !field1:
		return selfCheck{bothRefuse: "no baseline graph (field 1)"}
	case field3 > 1:
		return selfCheck{bothRefuse: "field 3 occurs more than once"}
	case nonEmpty:
		return selfCheck{baselineRefuse: "field 3 is not empty"}
	}
	return selfCheck{}
}

// checkJSON looks for duplicate keys, the refused empty-chaos spellings and
// banned attribute keys in the baseline half.
func checkJSON(data []byte) selfCheck {
	if err := noDuplicateKeys(data); err != nil {
		return selfCheck{bothRefuse: err.Error()}
	}
	var top map[string]json.RawMessage
	if err := json.Unmarshal(data, &top); err != nil {
		return selfCheck{bothRefuse: "not a JSON object: " + err.Error()}
	}
	for k := range top {
		if k != "baseline" && k != "traffic" && k != "chaos" {
			return selfCheck{bothRefuse: "unknown top-level key " + k}
		}
	}
	raw, ok := top["baseline"]
	if !ok || bytes.Equal(bytes.TrimSpace(raw), []byte("null")) {
		return selfCheck{bothRefuse: "no baseline graph"}
	}
	if key := bannedKeyIn(raw); key != "" {
		return selfCheck{bothRefuse: "banned baseline attribute " + key}
	}
	raw, ok = top["chaos"]
	if !ok {
		return selfCheck{}
	}
	t := bytes.TrimSpace(raw)
	if bytes.Equal(t, []byte("null")) {
		return selfCheck{bothRefuse: "chaos is null"}
	}
	var obj map[string]json.RawMessage
	if err := json.Unmarshal(t, &obj); err != nil {
		return selfCheck{bothRefuse: "chaos is not an object"}
	}
	if len(obj) == 0 {
		return selfCheck{} // exactly {}: the one empty spelling
	}
	allDefault := true
	for _, val := range obj {
		switch strings.TrimSpace(string(val)) {
		case "null", "[]", `""`, "0", "false":
		default:
			allDefault = false
		}
	}
	if allDefault {
		return selfCheck{bothRefuse: "an empty chaos spelled other than {}"}
	}
	return selfCheck{baselineRefuse: "chaos is not empty"}
}

// bannedKeyIn returns the first banned attribute key in a JSON subtree: the
// "key" of an element of any "attributes" array. A key inside an
// attribute's value (a kvlist) is data, not an attribute key, so the walk
// does not descend into an attribute.
func bannedKeyIn(raw json.RawMessage) string {
	var v any
	if json.Unmarshal(raw, &v) != nil {
		return ""
	}
	var walk func(any) string
	walk = func(x any) string {
		switch t := x.(type) {
		case map[string]any:
			for name, c := range t {
				if list, ok := c.([]any); ok && name == "attributes" {
					for _, a := range list {
						if kv, ok := a.(map[string]any); ok {
							if k, ok := kv["key"].(string); ok && BannedBaselineKey(k) {
								return k
							}
						}
					}
					continue
				}
				if r := walk(c); r != "" {
					return r
				}
			}
		case []any:
			for _, c := range t {
				if r := walk(c); r != "" {
					return r
				}
			}
		}
		return ""
	}
	return walk(v)
}

// noDuplicateKeys walks a JSON text and fails on a repeated key in any
// object.
func noDuplicateKeys(data []byte) error {
	dec := json.NewDecoder(bytes.NewReader(data))
	dec.UseNumber()
	var walk func() error
	walk = func() error {
		tok, err := dec.Token()
		if err != nil {
			return err
		}
		d, ok := tok.(json.Delim)
		if !ok {
			return nil
		}
		switch d {
		case '{':
			keys := map[string]bool{}
			for dec.More() {
				kt, err := dec.Token()
				if err != nil {
					return err
				}
				k := kt.(string)
				if keys[k] {
					return fmt.Errorf("duplicate key %q", k)
				}
				keys[k] = true
				if err := walk(); err != nil {
					return err
				}
			}
		case '[':
			for dec.More() {
				if err := walk(); err != nil {
					return err
				}
			}
		}
		_, err = dec.Token() // the closing delimiter
		return err
	}
	if err := walk(); err != nil {
		return err
	}
	if _, err := dec.Token(); !errors.Is(err, io.EOF) {
		return errors.New("trailing data after the JSON value")
	}
	return nil
}

var (
	yamlAnchor     = regexp.MustCompile(`(^|[\s\[{,:-])&[A-Za-z0-9_-]+`)
	yamlAlias      = regexp.MustCompile(`(^|[\s\[{,:-])\*[A-Za-z0-9_-]+`)
	yamlMerge      = regexp.MustCompile(`(^|[\s{,])<<\s*:`)
	yamlTag        = regexp.MustCompile(`(^|[\s\[{,])!`)
	yamlDirective  = regexp.MustCompile(`^(?:[ \t]*(?:#[^\n]*)?\r?\n)*%`)
	yamlDocMarker  = regexp.MustCompile(`(?m)^---([ \t]|\r?$)`)
	yamlBaseline   = regexp.MustCompile(`(?m)^baseline[ \t]*:`)
	yamlBaseBlock  = regexp.MustCompile(`(?m)^baseline[ \t]*:[ \t]*\r?\n[ \t]+\S`)
	yamlBaseNull   = regexp.MustCompile(`(?m)^baseline[ \t]*:[ \t]*(null|~|Null|NULL)?[ \t]*\r?$`)
	yamlTopKey     = regexp.MustCompile(`(?m)^([A-Za-z_][A-Za-z0-9_]*)[ \t]*:`)
	yamlChaosBlock = regexp.MustCompile(`(?m)^chaos[ \t]*:[ \t]*\r?\n[ \t]+\S`)
	yamlChaosNull  = regexp.MustCompile(`(?m)^chaos[ \t]*:[ \t]*(null|~|Null|NULL)?[ \t]*\r?$`)
	yamlChaosEmpty = regexp.MustCompile(`(?m)^chaos[ \t]*:[ \t]*\{[ \t]*\}[ \t]*\r?$`)
	yamlTopSplit   = regexp.MustCompile(`(?m)^(traffic|chaos)[ \t]*:`)
	yamlKey        = regexp.MustCompile(`key:\s*"?([A-Za-z0-9_.]+)"?`)
)

// yamlExtraDocument reports a second document: a "---" marker after
// content, or two markers.
func yamlExtraDocument(s string) bool {
	locs := yamlDocMarker.FindAllStringIndex(s, -1)
	if len(locs) > 1 {
		return true
	}
	if len(locs) == 1 {
		for _, line := range strings.Split(s[:locs[0][0]], "\n") {
			if t := strings.TrimSpace(line); t != "" && !strings.HasPrefix(t, "#") {
				return true
			}
		}
	}
	return false
}

// checkYAML is a text-level reading, deliberately crude: it can only claim
// refusals, and a false claim fails the build where a human looks at it.
func checkYAML(data []byte) selfCheck {
	s := string(data)
	switch {
	case yamlMerge.MatchString(s):
		return selfCheck{bothRefuse: "a YAML merge key"}
	case yamlAnchor.MatchString(s):
		return selfCheck{bothRefuse: "a YAML anchor"}
	case yamlAlias.MatchString(s):
		return selfCheck{bothRefuse: "a YAML alias"}
	case strings.ContainsAny(s, "\u0085\u2028\u2029"):
		return selfCheck{bothRefuse: "U+0085, U+2028 or U+2029"}
	case yamlDirective.MatchString(s):
		return selfCheck{bothRefuse: "a YAML directive"}
	case yamlTag.MatchString(s):
		return selfCheck{bothRefuse: "a YAML tag"}
	case yamlExtraDocument(s):
		return selfCheck{bothRefuse: "more than one YAML document"}
	case !yamlBaseline.MatchString(s):
		return selfCheck{bothRefuse: "no baseline graph"}
	case !yamlBaseBlock.MatchString(s) && yamlBaseNull.MatchString(s):
		return selfCheck{bothRefuse: "baseline is null"}
	}
	seen := map[string]bool{}
	for _, m := range yamlTopKey.FindAllStringSubmatch(s, -1) {
		if seen[m[1]] {
			return selfCheck{bothRefuse: "duplicate top-level key " + m[1]}
		}
		seen[m[1]] = true
	}
	chaosBlock := yamlChaosBlock.MatchString(s)
	if !chaosBlock && yamlChaosNull.MatchString(s) {
		return selfCheck{bothRefuse: "chaos is null"}
	}
	// The baseline half is everything before the top-level traffic or
	// chaos key.
	base := s
	if i := yamlTopSplit.FindStringIndex(s); i != nil {
		base = s[:i[0]]
	}
	for _, m := range yamlKey.FindAllStringSubmatch(base, -1) {
		if BannedBaselineKey(m[1]) {
			return selfCheck{bothRefuse: "banned baseline attribute " + m[1]}
		}
	}
	hasChaos := regexp.MustCompile(`(?m)^chaos[ \t]*:`).MatchString(s)
	if hasChaos && !yamlChaosEmpty.MatchString(s) {
		return selfCheck{baselineRefuse: "chaos is not empty"}
	}
	return selfCheck{}
}
