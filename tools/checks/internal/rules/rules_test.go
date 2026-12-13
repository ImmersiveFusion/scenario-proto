// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

package rules

import (
	"strings"
	"testing"

	"google.golang.org/protobuf/proto"
	"google.golang.org/protobuf/types/descriptorpb"
)

const ver = "v1development"

func msgField(name string, num int32, typeName string) *descriptorpb.FieldDescriptorProto {
	return &descriptorpb.FieldDescriptorProto{
		Name:     proto.String(name),
		JsonName: proto.String(jsonName(&descriptorpb.FieldDescriptorProto{Name: proto.String(name)})),
		Number:   proto.Int32(num),
		Label:    descriptorpb.FieldDescriptorProto_LABEL_OPTIONAL.Enum(),
		Type:     descriptorpb.FieldDescriptorProto_TYPE_MESSAGE.Enum(),
		TypeName: proto.String(typeName),
	}
}

func ourFileDesc(pkg string, deps []string, msgs ...*descriptorpb.DescriptorProto) *descriptorpb.FileDescriptorProto {
	return &descriptorpb.FileDescriptorProto{
		Name:        proto.String(OurRoot + pkg + "/" + ver + "/" + pkg + ".proto"),
		Package:     proto.String(OurPkgPrefix + pkg + "." + ver),
		Dependency:  deps,
		Syntax:      proto.String("proto3"),
		MessageType: msgs,
		Options: &descriptorpb.FileOptions{
			GoPackage:       proto.String(GoModuleRoot + "/" + pkg + "/" + ver),
			CsharpNamespace: proto.String(CSharpNSRoot + strings.ToUpper(pkg[:1]) + pkg[1:] + ".V1Development"),
		},
	}
}

func otelFile(path, goPkg string) *descriptorpb.FileDescriptorProto {
	return &descriptorpb.FileDescriptorProto{
		Name:    proto.String(path),
		Package: proto.String("opentelemetry.proto.x.v1"),
		Syntax:  proto.String("proto3"),
		Options: &descriptorpb.FileOptions{GoPackage: proto.String(goPkg)},
	}
}

const (
	graphT   = ".immersivefusion.proto.baseline.v1development.Graph"
	trafficT = ".immersivefusion.proto.baseline.v1development.Traffic"
	chaosT   = ".immersivefusion.proto.chaos.v1development.Chaos"
)

func baselinePath() string { return OurRoot + "baseline/" + ver + "/baseline.proto" }
func chaosPath() string    { return OurRoot + "chaos/" + ver + "/chaos.proto" }

// goodSet mirrors the committed protos in shape.
func goodSet() []*descriptorpb.FileDescriptorProto {
	baseline := ourFileDesc(PkgBaseline,
		[]string{"google/protobuf/duration.proto", "opentelemetry/proto/common/v1/common.proto"},
		&descriptorpb.DescriptorProto{Name: proto.String("BaselinePayload"), Field: []*descriptorpb.FieldDescriptorProto{
			msgField("baseline", 1, graphT), msgField("traffic", 2, trafficT),
		}},
		&descriptorpb.DescriptorProto{Name: proto.String("Graph")},
		&descriptorpb.DescriptorProto{Name: proto.String("Traffic")},
	)
	chaos := ourFileDesc(PkgChaos,
		[]string{baselinePath(), "opentelemetry/proto/trace/v1/trace.proto"},
		&descriptorpb.DescriptorProto{Name: proto.String("Chaos"), Field: []*descriptorpb.FieldDescriptorProto{
			// Chaos may use span status; the ban is for baseline only.
			msgField("status", 1, ".opentelemetry.proto.trace.v1.Status"),
		}},
	)
	payload := ourFileDesc(PkgPayload,
		[]string{baselinePath(), chaosPath()},
		&descriptorpb.DescriptorProto{Name: proto.String("Payload"), Field: []*descriptorpb.FieldDescriptorProto{
			msgField("baseline", 1, graphT), msgField("traffic", 2, trafficT), msgField("chaos", 3, chaosT),
		}},
	)
	return []*descriptorpb.FileDescriptorProto{
		{Name: proto.String("google/protobuf/duration.proto"), Package: proto.String("google.protobuf"),
			Options: &descriptorpb.FileOptions{GoPackage: proto.String("google.golang.org/protobuf/types/known/durationpb")}},
		otelFile("opentelemetry/proto/common/v1/common.proto", "go.opentelemetry.io/proto/otlp/common/v1"),
		otelFile("opentelemetry/proto/trace/v1/trace.proto", "go.opentelemetry.io/proto/otlp/trace/v1"),
		baseline, chaos, payload,
	}
}

func find(files []*descriptorpb.FileDescriptorProto, pkg string) *descriptorpb.FileDescriptorProto {
	for _, f := range files {
		if strings.HasPrefix(f.GetName(), OurRoot+pkg+"/") {
			return f
		}
	}
	panic("no file for " + pkg)
}

func msg(f *descriptorpb.FileDescriptorProto, name string) *descriptorpb.DescriptorProto {
	for _, m := range f.GetMessageType() {
		if m.GetName() == name {
			return m
		}
	}
	panic("no message " + name)
}

func expectClean(t *testing.T, v Violations) {
	t.Helper()
	if len(v) != 0 {
		t.Fatalf("want no violations, got:\n%s", strings.Join(v.Sorted(), "\n"))
	}
}

func expectViolation(t *testing.T, v Violations, substr string) {
	t.Helper()
	for _, s := range v {
		if strings.Contains(s, substr) {
			return
		}
	}
	t.Fatalf("want a violation containing %q, got:\n%s", substr, strings.Join(v.Sorted(), "\n"))
}

func TestAllCleanOnGoodSet(t *testing.T) {
	expectClean(t, All(goodSet()))
}

func TestImportsBaselineMustNotImportChaos(t *testing.T) {
	files := goodSet()
	b := find(files, PkgBaseline)
	b.Dependency = append(b.Dependency, chaosPath())
	expectViolation(t, Imports(files), "must not import")
}

func TestImportsChaosMustNotImportPayload(t *testing.T) {
	files := goodSet()
	c := find(files, PkgChaos)
	c.Dependency = append(c.Dependency, OurRoot+"payload/"+ver+"/payload.proto")
	expectViolation(t, Imports(files), "must not import")
}

func TestImportsForeignDependencyRefused(t *testing.T) {
	files := goodSet()
	b := find(files, PkgBaseline)
	b.Dependency = append(b.Dependency, "validate/validate.proto")
	expectViolation(t, Imports(files), "only OpenTelemetry protos")
}

func TestImportsUnknownPackageRefused(t *testing.T) {
	files := append(goodSet(), ourFileDesc("extra", nil))
	expectViolation(t, Imports(files), "not in the import-direction table")
}

func TestImportsPublicImportRefused(t *testing.T) {
	files := goodSet()
	p := find(files, PkgPayload)
	p.PublicDependency = []int32{1}
	expectViolation(t, Imports(files), "public imports")
}

func TestImportsPackageMustMatchPath(t *testing.T) {
	files := goodSet()
	find(files, PkgChaos).Package = proto.String("immersivefusion.proto.baseline.v1development")
	expectViolation(t, Imports(files), "want \"immersivefusion.proto.chaos.v1development\"")
}

func TestParityFieldNameDiffers(t *testing.T) {
	files := goodSet()
	m := msg(find(files, PkgBaseline), "BaselinePayload")
	m.Field[0].Name = proto.String("graph")
	m.Field[0].JsonName = proto.String("graph")
	v := Parity(files)
	expectViolation(t, v, "field 1 name")
	expectViolation(t, v, "field 1 JSON name")
}

func TestParityJSONNameDiffers(t *testing.T) {
	files := goodSet()
	m := msg(find(files, PkgBaseline), "BaselinePayload")
	m.Field[1].JsonName = proto.String("load")
	expectViolation(t, Parity(files), "field 2 JSON name")
}

func TestParityTypeDiffers(t *testing.T) {
	files := goodSet()
	m := msg(find(files, PkgBaseline), "BaselinePayload")
	m.Field[1].TypeName = proto.String(graphT)
	expectViolation(t, Parity(files), "field 2 type")
}

func TestParityCardinalityDiffers(t *testing.T) {
	files := goodSet()
	m := msg(find(files, PkgBaseline), "BaselinePayload")
	m.Field[0].Label = descriptorpb.FieldDescriptorProto_LABEL_REPEATED.Enum()
	expectViolation(t, Parity(files), "cardinality")
}

func TestParityNoField3(t *testing.T) {
	files := goodSet()
	m := msg(find(files, PkgBaseline), "BaselinePayload")
	m.Field = append(m.Field, msgField("extra", 3, graphT))
	expectViolation(t, Parity(files), "fields 1 and 2 only")
}

func TestParityNoReserved3(t *testing.T) {
	files := goodSet()
	m := msg(find(files, PkgBaseline), "BaselinePayload")
	m.ReservedRange = []*descriptorpb.DescriptorProto_ReservedRange{{Start: proto.Int32(3), End: proto.Int32(4)}}
	expectViolation(t, Parity(files), "must not reserve field 3")
}

func TestParityNoReservedRangeSpanning3(t *testing.T) {
	files := goodSet()
	m := msg(find(files, PkgBaseline), "BaselinePayload")
	m.ReservedRange = []*descriptorpb.DescriptorProto_ReservedRange{{Start: proto.Int32(3), End: proto.Int32(100)}}
	expectViolation(t, Parity(files), "must not reserve field 3")
}

func TestParityReservedRangeAbove3IsFine(t *testing.T) {
	files := goodSet()
	m := msg(find(files, PkgBaseline), "BaselinePayload")
	m.ReservedRange = []*descriptorpb.DescriptorProto_ReservedRange{{Start: proto.Int32(4), End: proto.Int32(5)}}
	expectClean(t, Parity(files))
}

func TestParityNoReservedChaosName(t *testing.T) {
	files := goodSet()
	m := msg(find(files, PkgBaseline), "BaselinePayload")
	m.ReservedName = []string{"chaos"}
	expectViolation(t, Parity(files), "must not reserve the name")
}

func TestParityPayloadNeedsChaosField(t *testing.T) {
	files := goodSet()
	m := msg(find(files, PkgPayload), "Payload")
	m.Field = m.Field[:2]
	expectViolation(t, Parity(files), "has no field 3")
}

func TestParityMissingBaselinePayload(t *testing.T) {
	files := goodSet()
	b := find(files, PkgBaseline)
	b.MessageType = b.MessageType[1:]
	expectViolation(t, Parity(files), "has no BaselinePayload")
}

func TestJSONNameDefault(t *testing.T) {
	f := &descriptorpb.FieldDescriptorProto{Name: proto.String("requests_per_second")}
	if got := jsonName(f); got != "requestsPerSecond" {
		t.Fatalf("jsonName = %q", got)
	}
}

func TestBansAnyImport(t *testing.T) {
	files := goodSet()
	b := find(files, PkgBaseline)
	b.Dependency = append(b.Dependency, "google/protobuf/any.proto")
	expectViolation(t, BaselineBans(files), "any.proto")
}

func TestBansAnyField(t *testing.T) {
	files := goodSet()
	g := msg(find(files, PkgBaseline), "Graph")
	g.Field = append(g.Field, msgField("extra", 9, ".google.protobuf.Any"))
	expectViolation(t, BaselineBans(files), "google.protobuf.Any")
}

func TestBansAnyFieldNested(t *testing.T) {
	files := goodSet()
	g := msg(find(files, PkgBaseline), "Graph")
	g.NestedType = []*descriptorpb.DescriptorProto{{Name: proto.String("Inner"), Field: []*descriptorpb.FieldDescriptorProto{
		msgField("x", 1, ".google.protobuf.Any"),
	}}}
	expectViolation(t, BaselineBans(files), "Graph.Inner.x uses google.protobuf.Any")
}

func TestBansExtensionRange(t *testing.T) {
	files := goodSet()
	g := msg(find(files, PkgBaseline), "Graph")
	g.ExtensionRange = []*descriptorpb.DescriptorProto_ExtensionRange{{Start: proto.Int32(100), End: proto.Int32(200)}}
	expectViolation(t, BaselineBans(files), "extension range")
}

func TestBansFileExtension(t *testing.T) {
	files := goodSet()
	b := find(files, PkgBaseline)
	b.Extension = []*descriptorpb.FieldDescriptorProto{msgField("ext", 1000, graphT)}
	expectViolation(t, BaselineBans(files), "declares extensions")
}

func TestBansSpanStatusInBaseline(t *testing.T) {
	files := goodSet()
	g := msg(find(files, PkgBaseline), "Graph")
	g.Field = append(g.Field, msgField("status", 9, ".opentelemetry.proto.trace.v1.Status"))
	expectViolation(t, BaselineBans(files), "span status")
}

func TestBansDoNotApplyToChaos(t *testing.T) {
	files := goodSet()
	c := find(files, PkgChaos)
	c.Dependency = append(c.Dependency, "google/protobuf/any.proto")
	expectClean(t, BaselineBans(files))
}

func TestConventionsEnumZero(t *testing.T) {
	files := goodSet()
	c := find(files, PkgChaos)
	c.EnumType = []*descriptorpb.EnumDescriptorProto{{Name: proto.String("Mode"), Value: []*descriptorpb.EnumValueDescriptorProto{
		{Name: proto.String("MODE_NONE"), Number: proto.Int32(0)},
	}}}
	expectViolation(t, Conventions(files), "_UNSPECIFIED")
	c.EnumType[0].Value[0].Name = proto.String("MODE_UNSPECIFIED")
	expectClean(t, Conventions(files))
}

func TestConventionsNestedEnumZero(t *testing.T) {
	files := goodSet()
	m := msg(find(files, PkgChaos), "Chaos")
	m.EnumType = []*descriptorpb.EnumDescriptorProto{{Name: proto.String("Kind"), Value: []*descriptorpb.EnumValueDescriptorProto{
		{Name: proto.String("KIND_DEFAULT"), Number: proto.Int32(0)},
	}}}
	expectViolation(t, Conventions(files), "Chaos.Kind")
}

func TestGoPackageHijackRefused(t *testing.T) {
	files := goodSet()
	find(files, PkgBaseline).Options.GoPackage = proto.String("github.com/someone-else/module/baseline")
	expectViolation(t, GoPackages(files), "want exactly")
}

func TestGoPackageAliasRefused(t *testing.T) {
	files := goodSet()
	find(files, PkgBaseline).Options.GoPackage = proto.String(GoModuleRoot + "/baseline/" + ver + ";baselinev1")
	expectViolation(t, GoPackages(files), "want exactly")
}

func TestGoPackageOTelMustMapToOtlp(t *testing.T) {
	files := goodSet()
	files[1].Options.GoPackage = proto.String("github.com/ImmersiveFusion/scenario-proto-go/otlp/common/v1")
	expectViolation(t, GoPackages(files), "go.opentelemetry.io/proto/otlp/")
}

func TestGoPackageUnknownRootRefused(t *testing.T) {
	files := append(goodSet(), otelFile("vendor/x.proto", "example.com/x"))
	expectViolation(t, GoPackages(files), "outside the allowlisted roots")
}

func TestCSharpNamespaceRequired(t *testing.T) {
	files := goodSet()
	find(files, PkgChaos).Options.CsharpNamespace = nil
	expectViolation(t, GoPackages(files), "csharp_namespace")
}

func TestClassifyBadPath(t *testing.T) {
	if _, ours, err := classify("immersivefusion/proto/baseline.proto"); !ours || err == nil {
		t.Fatalf("want a path error, got ours=%v err=%v", ours, err)
	}
	if _, ours, _ := classify("opentelemetry/proto/trace/v1/trace.proto"); ours {
		t.Fatal("an OTel file is not ours")
	}
}
