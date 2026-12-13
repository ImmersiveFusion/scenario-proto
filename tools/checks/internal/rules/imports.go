// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

package rules

import (
	"strings"

	"google.golang.org/protobuf/types/descriptorpb"
)

// allowedOurImports lists, per package, which of our packages it may
// import. The direction is one way: payload imports chaos and baseline,
// chaos imports baseline, and baseline imports none of ours. A package
// that is not in this table fails, so adding one is a reviewed change.
var allowedOurImports = map[string]map[string]bool{
	PkgBaseline: {},
	PkgChaos:    {PkgBaseline: true},
	PkgPayload:  {PkgBaseline: true, PkgChaos: true},
}

// Imports checks the import direction (departure D2) and that our packages
// import nothing beyond OpenTelemetry protos and Google well-known types.
// Public and weak imports are refused everywhere in our packages: a public
// import would re-export one package's types through another.
func Imports(files []*descriptorpb.FileDescriptorProto) Violations {
	var v Violations
	for _, fd := range files {
		f, ours, err := classify(fd.GetName())
		if !ours {
			continue
		}
		if err != nil {
			v.addf("imports: %v", err)
			continue
		}
		allowed, known := allowedOurImports[f.pkg]
		if !known {
			v.addf("imports: %s: package %q is not in the import-direction table (tools/checks/internal/rules/imports.go)", fd.GetName(), f.pkg)
			continue
		}
		wantPkg := OurPkgPrefix + f.pkg + "." + f.version
		if fd.GetPackage() != wantPkg {
			v.addf("imports: %s: package is %q, want %q", fd.GetName(), fd.GetPackage(), wantPkg)
		}
		if len(fd.GetPublicDependency()) > 0 {
			v.addf("imports: %s: public imports are not allowed", fd.GetName())
		}
		if len(fd.GetWeakDependency()) > 0 {
			v.addf("imports: %s: weak imports are not allowed", fd.GetName())
		}
		for _, dep := range fd.GetDependency() {
			switch {
			case strings.HasPrefix(dep, GoogleWKTRoot), strings.HasPrefix(dep, OTelRoot):
				// Allowed for every package. BaselineBans narrows this for
				// google/protobuf/any.proto.
			case strings.HasPrefix(dep, OurRoot):
				df, _, derr := classify(dep)
				if derr != nil {
					v.addf("imports: %s imports %s: %v", fd.GetName(), dep, derr)
					continue
				}
				if df.pkg == f.pkg {
					continue // same package, another file
				}
				if !allowed[df.pkg] {
					v.addf("imports: %s (%s) must not import %s (%s): the direction is payload -> chaos -> baseline", fd.GetName(), f.pkg, dep, df.pkg)
				}
			default:
				v.addf("imports: %s imports %s: only OpenTelemetry protos, Google well-known types and this repo's packages are allowed", fd.GetName(), dep)
			}
		}
	}
	return v
}
