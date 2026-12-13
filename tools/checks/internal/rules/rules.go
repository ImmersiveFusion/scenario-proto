// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

// Package rules holds the contract checks that run over a descriptor set
// built from this repo (`buf build -o`). Each check returns every violation
// it finds, so one CI run shows them all.
package rules

import (
	"fmt"
	"regexp"
	"sort"
	"strings"

	"google.golang.org/protobuf/types/descriptorpb"
)

// OurRoot is the directory, and the package prefix, of this repo's protos.
const (
	OurRoot       = "immersivefusion/proto/"
	OurPkgPrefix  = "immersivefusion.proto."
	GoModuleRoot  = "github.com/ImmersiveFusion/scenario-proto-go"
	CSharpNSRoot  = "IF.Scenario.Proto."
	OTelRoot      = "opentelemetry/proto/"
	OTelGoRoot    = "go.opentelemetry.io/proto/otlp/"
	GoogleWKTRoot = "google/protobuf/"
	GoogleWKTGo   = "google.golang.org/protobuf/types/known/"
)

// Package names, as the directory under OurRoot.
const (
	PkgBaseline = "baseline"
	PkgChaos    = "chaos"
	PkgPayload  = "payload"
)

var ourPath = regexp.MustCompile(`^immersivefusion/proto/([a-z][a-z0-9_]*)/(v[0-9]+(?:development|alpha[0-9]*|beta[0-9]*)?)/[a-z0-9_]+\.proto$`)

// ourFile describes one of this repo's proto files.
type ourFile struct {
	pkg     string // baseline, chaos or payload
	version string // v1development, ...
}

// classify returns the package and version for a file under OurRoot. ok is
// false for files outside OurRoot. err is set for a file under OurRoot whose
// path does not have the expected shape.
func classify(name string) (f ourFile, ok bool, err error) {
	if !strings.HasPrefix(name, OurRoot) {
		return ourFile{}, false, nil
	}
	m := ourPath.FindStringSubmatch(name)
	if m == nil {
		return ourFile{}, true, fmt.Errorf("%s: path must be %s<package>/<version>/<file>.proto", name, OurRoot)
	}
	return ourFile{pkg: m[1], version: m[2]}, true, nil
}

// Violations is a list of rule failures.
type Violations []string

func (v *Violations) addf(format string, args ...any) {
	*v = append(*v, fmt.Sprintf(format, args...))
}

// Sorted returns the violations in a stable order.
func (v Violations) Sorted() []string {
	out := append([]string(nil), v...)
	sort.Strings(out)
	return out
}

// walkMessages calls fn for every message in the file, nested ones
// included, with its fully qualified name (no leading dot).
func walkMessages(fd *descriptorpb.FileDescriptorProto, fn func(full string, m *descriptorpb.DescriptorProto)) {
	var walk func(prefix string, ms []*descriptorpb.DescriptorProto)
	walk = func(prefix string, ms []*descriptorpb.DescriptorProto) {
		for _, m := range ms {
			full := prefix + "." + m.GetName()
			fn(full, m)
			walk(full, m.GetNestedType())
		}
	}
	walk(fd.GetPackage(), fd.GetMessageType())
}

// walkEnums calls fn for every enum in the file, nested ones included.
func walkEnums(fd *descriptorpb.FileDescriptorProto, fn func(full string, e *descriptorpb.EnumDescriptorProto)) {
	for _, e := range fd.GetEnumType() {
		fn(fd.GetPackage()+"."+e.GetName(), e)
	}
	walkMessages(fd, func(full string, m *descriptorpb.DescriptorProto) {
		for _, e := range m.GetEnumType() {
			fn(full+"."+e.GetName(), e)
		}
	})
}

// All runs every descriptor check and returns the combined violations.
func All(files []*descriptorpb.FileDescriptorProto) Violations {
	var v Violations
	v = append(v, Imports(files)...)
	v = append(v, Parity(files)...)
	v = append(v, BaselineBans(files)...)
	v = append(v, Conventions(files)...)
	v = append(v, GoPackages(files)...)
	return v
}
