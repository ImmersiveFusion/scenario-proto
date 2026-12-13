// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

// Package descset loads a FileDescriptorSet written by `buf build -o`.
package descset

import (
	"fmt"
	"os"

	"google.golang.org/protobuf/proto"
	"google.golang.org/protobuf/types/descriptorpb"
)

// Load reads a binary FileDescriptorSet. A buf image is wire compatible
// with a FileDescriptorSet, so either output of `buf build -o` works.
func Load(path string) ([]*descriptorpb.FileDescriptorProto, error) {
	b, err := os.ReadFile(path)
	if err != nil {
		return nil, err
	}
	var set descriptorpb.FileDescriptorSet
	// DiscardUnknown drops buf's image-only extensions on each file.
	if err := (proto.UnmarshalOptions{DiscardUnknown: true}).Unmarshal(b, &set); err != nil {
		return nil, fmt.Errorf("%s: not a FileDescriptorSet: %w", path, err)
	}
	if len(set.GetFile()) == 0 {
		return nil, fmt.Errorf("%s: the descriptor set holds no files", path)
	}
	return set.GetFile(), nil
}
