// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

package descset

import (
	"os"
	"path/filepath"
	"testing"

	"google.golang.org/protobuf/proto"
	"google.golang.org/protobuf/types/descriptorpb"
)

func TestLoad(t *testing.T) {
	set := &descriptorpb.FileDescriptorSet{File: []*descriptorpb.FileDescriptorProto{{Name: proto.String("a.proto")}}}
	b, err := proto.Marshal(set)
	if err != nil {
		t.Fatal(err)
	}
	p := filepath.Join(t.TempDir(), "set.binpb")
	if err := os.WriteFile(p, b, 0o644); err != nil {
		t.Fatal(err)
	}
	files, err := Load(p)
	if err != nil || len(files) != 1 || files[0].GetName() != "a.proto" {
		t.Fatalf("got %v, %v", files, err)
	}
}

func TestLoadEmpty(t *testing.T) {
	p := filepath.Join(t.TempDir(), "empty.binpb")
	if err := os.WriteFile(p, nil, 0o644); err != nil {
		t.Fatal(err)
	}
	if _, err := Load(p); err == nil {
		t.Fatal("an empty set must fail")
	}
}
