// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

package rules

import (
	"strings"

	"google.golang.org/protobuf/types/descriptorpb"
)

// Types the baseline package must never use. Any would let chaos ride in
// the baseline half unseen; Status and StatusCode would let the baseline
// set span status, which only chaos does.
var bannedBaselineTypes = map[string]string{
	".google.protobuf.Any":                            "google.protobuf.Any",
	".opentelemetry.proto.trace.v1.Status":            "span status",
	".opentelemetry.proto.trace.v1.Status.StatusCode": "span status code",
}

// BaselineBans checks that the baseline package stays chaos free in shape:
// no google.protobuf.Any (as an import or a field type), no span status
// types, no extension ranges and no extensions. The attribute-key ban is
// data, not schema, so the reference decoders enforce it (see
// docs/specification.md) and the conformance vectors pin it.
func BaselineBans(files []*descriptorpb.FileDescriptorProto) Violations {
	var v Violations
	for _, fd := range files {
		f, ours, err := classify(fd.GetName())
		if !ours || err != nil || f.pkg != PkgBaseline {
			continue
		}
		for _, dep := range fd.GetDependency() {
			if dep == "google/protobuf/any.proto" {
				v.addf("bans: %s imports google/protobuf/any.proto", fd.GetName())
			}
		}
		if len(fd.GetExtension()) > 0 {
			v.addf("bans: %s declares extensions", fd.GetName())
		}
		walkMessages(fd, func(full string, m *descriptorpb.DescriptorProto) {
			if len(m.GetExtensionRange()) > 0 {
				v.addf("bans: %s has an extension range", full)
			}
			if len(m.GetExtension()) > 0 {
				v.addf("bans: %s declares extensions", full)
			}
			for _, fld := range m.GetField() {
				if what, bad := bannedBaselineTypes[fld.GetTypeName()]; bad {
					v.addf("bans: %s.%s uses %s", full, fld.GetName(), what)
				}
			}
		})
	}
	return v
}

// Conventions checks rules copied from OpenTelemetry's CONTRIBUTING.md
// that a descriptor can show (parity row P5): every enum's zero value ends
// in _UNSPECIFIED. Field deletion and renumbering are caught by
// `buf breaking` against the last release tag.
func Conventions(files []*descriptorpb.FileDescriptorProto) Violations {
	var v Violations
	for _, fd := range files {
		_, ours, err := classify(fd.GetName())
		if !ours || err != nil {
			continue
		}
		if fd.GetSyntax() != "proto3" {
			v.addf("conventions: %s: syntax must be proto3", fd.GetName())
		}
		walkEnums(fd, func(full string, e *descriptorpb.EnumDescriptorProto) {
			for _, ev := range e.GetValue() {
				if ev.GetNumber() == 0 && !strings.HasSuffix(ev.GetName(), "_UNSPECIFIED") {
					v.addf("conventions: %s: the zero value %s must end in _UNSPECIFIED", full, ev.GetName())
				}
			}
		})
	}
	return v
}

// GoPackages is the go_package allowlist. A proto cannot point generated
// Go code at another module: our files must use exactly
// github.com/ImmersiveFusion/scenario-proto-go/<package>/<version>, the
// OpenTelemetry files must map onto go.opentelemetry.io/proto/otlp (plan
// D11), and the well-known types onto google.golang.org/protobuf. Our files
// must also set a csharp_namespace under IF.Scenario.Proto.
func GoPackages(files []*descriptorpb.FileDescriptorProto) Violations {
	var v Violations
	for _, fd := range files {
		name := fd.GetName()
		gp := fd.GetOptions().GetGoPackage()
		f, ours, err := classify(name)
		switch {
		case ours:
			if err != nil {
				v.addf("go_package: %v", err)
				continue
			}
			want := GoModuleRoot + "/" + f.pkg + "/" + f.version
			if gp != want {
				v.addf("go_package: %s is %q, want exactly %q", name, gp, want)
			}
			if ns := fd.GetOptions().GetCsharpNamespace(); !strings.HasPrefix(ns, CSharpNSRoot) {
				v.addf("csharp_namespace: %s is %q, want a namespace under %s", name, ns, CSharpNSRoot)
			}
		case strings.HasPrefix(name, OTelRoot):
			if !strings.HasPrefix(gp, OTelGoRoot) || strings.Contains(gp, ";") {
				v.addf("go_package: %s is %q, want a package under %s", name, gp, OTelGoRoot)
			}
		case strings.HasPrefix(name, GoogleWKTRoot):
			if !strings.HasPrefix(gp, GoogleWKTGo) && !strings.HasPrefix(gp, "google.golang.org/protobuf/types/") {
				v.addf("go_package: %s is %q, want a package under google.golang.org/protobuf/types/", name, gp)
			}
		default:
			v.addf("go_package: %s is outside the allowlisted roots (%s, %s, %s)", name, OurRoot, OTelRoot, GoogleWKTRoot)
		}
	}
	return v
}
