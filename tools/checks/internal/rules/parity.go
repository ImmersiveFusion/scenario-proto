// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

package rules

import (
	"strings"
	"unicode"

	"google.golang.org/protobuf/types/descriptorpb"
)

// The messages the parity check pairs, per version.
const (
	BaselinePayloadName = "BaselinePayload"
	PayloadName         = "Payload"
	ChaosFieldNumber    = 3
	ChaosFieldName      = "chaos"
)

// Parity checks that, for every version, BaselinePayload equals Payload
// fields 1 and 2 in number, name, JSON name, type and cardinality, and that
// BaselinePayload has no field 3 and does not reserve 3 or "chaos". A
// reserved number or name would let some text parsers skip chaos silently,
// turning a refusal into an accept.
func Parity(files []*descriptorpb.FileDescriptorProto) Violations {
	var v Violations
	baseline := map[string]*descriptorpb.DescriptorProto{} // by version
	payload := map[string]*descriptorpb.DescriptorProto{}
	for _, fd := range files {
		f, ours, err := classify(fd.GetName())
		if !ours || err != nil {
			continue
		}
		for _, m := range fd.GetMessageType() {
			switch {
			case f.pkg == PkgBaseline && m.GetName() == BaselinePayloadName:
				baseline[f.version] = m
			case f.pkg == PkgPayload && m.GetName() == PayloadName:
				payload[f.version] = m
			}
		}
	}
	if len(payload) == 0 {
		v.addf("parity: no %s message found in any payload package", PayloadName)
	}
	for ver, p := range payload {
		b, ok := baseline[ver]
		if !ok {
			v.addf("parity: payload/%s has %s but baseline/%s has no %s", ver, PayloadName, ver, BaselinePayloadName)
			continue
		}
		v = append(v, comparePayloads(ver, b, p)...)
	}
	for ver := range baseline {
		if _, ok := payload[ver]; !ok {
			v.addf("parity: baseline/%s has %s but payload/%s has no %s", ver, BaselinePayloadName, ver, PayloadName)
		}
	}
	return v
}

func comparePayloads(ver string, b, p *descriptorpb.DescriptorProto) Violations {
	var v Violations
	bf := fieldsByNumber(b)
	pf := fieldsByNumber(p)
	for n := range bf {
		if n != 1 && n != 2 {
			v.addf("parity: %s/%s.%s has field %d; it may have fields 1 and 2 only", PkgBaseline, ver, BaselinePayloadName, n)
		}
	}
	for _, n := range []int32{1, 2} {
		x, okb := bf[n]
		y, okp := pf[n]
		if !okb || !okp {
			v.addf("parity: field %d must exist in both %s and %s (%s)", n, BaselinePayloadName, PayloadName, ver)
			continue
		}
		if x.GetName() != y.GetName() {
			v.addf("parity: field %d name %q != %q (%s)", n, x.GetName(), y.GetName(), ver)
		}
		if jsonName(x) != jsonName(y) {
			v.addf("parity: field %d JSON name %q != %q (%s)", n, jsonName(x), jsonName(y), ver)
		}
		if x.GetType() != y.GetType() || x.GetTypeName() != y.GetTypeName() {
			v.addf("parity: field %d type %v %s != %v %s (%s)", n, x.GetType(), x.GetTypeName(), y.GetType(), y.GetTypeName(), ver)
		}
		if x.GetLabel() != y.GetLabel() || x.GetProto3Optional() != y.GetProto3Optional() || x.OneofIndex != nil || y.OneofIndex != nil {
			v.addf("parity: field %d cardinality differs or is in a oneof (%s)", n, ver)
		}
	}
	for _, r := range b.GetReservedRange() {
		// Reserved ranges are [start, end).
		if r.GetStart() <= ChaosFieldNumber && ChaosFieldNumber < r.GetEnd() {
			v.addf("parity: %s must not reserve field %d (%s)", BaselinePayloadName, ChaosFieldNumber, ver)
		}
	}
	for _, name := range b.GetReservedName() {
		if name == ChaosFieldName {
			v.addf("parity: %s must not reserve the name %q (%s)", BaselinePayloadName, ChaosFieldName, ver)
		}
	}
	for _, f := range b.GetField() {
		if f.GetName() == ChaosFieldName || jsonName(f) == ChaosFieldName {
			v.addf("parity: %s must not have a field named %q (%s)", BaselinePayloadName, ChaosFieldName, ver)
		}
	}
	if len(b.GetExtensionRange()) > 0 || len(b.GetOneofDecl()) > 0 {
		v.addf("parity: %s must have no extension ranges and no oneofs (%s)", BaselinePayloadName, ver)
	}
	c, ok := pf[ChaosFieldNumber]
	switch {
	case !ok:
		v.addf("parity: %s has no field %d (%s)", PayloadName, ChaosFieldNumber, ver)
	case c.GetName() != ChaosFieldName || c.GetType() != descriptorpb.FieldDescriptorProto_TYPE_MESSAGE ||
		c.GetLabel() == descriptorpb.FieldDescriptorProto_LABEL_REPEATED:
		v.addf("parity: %s field %d must be the singular message field %q (%s)", PayloadName, ChaosFieldNumber, ChaosFieldName, ver)
	}
	return v
}

func fieldsByNumber(m *descriptorpb.DescriptorProto) map[int32]*descriptorpb.FieldDescriptorProto {
	out := map[int32]*descriptorpb.FieldDescriptorProto{}
	for _, f := range m.GetField() {
		out[f.GetNumber()] = f
	}
	return out
}

// jsonName returns the field's JSON name, computing protoc's default when
// the descriptor does not carry one.
func jsonName(f *descriptorpb.FieldDescriptorProto) string {
	if f.JsonName != nil {
		return f.GetJsonName()
	}
	var sb strings.Builder
	upper := false
	for _, r := range f.GetName() {
		if r == '_' {
			upper = true
			continue
		}
		if upper {
			sb.WriteRune(unicode.ToUpper(r))
			upper = false
		} else {
			sb.WriteRune(r)
		}
	}
	return sb.String()
}
