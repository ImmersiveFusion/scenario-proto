// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

namespace IF.Scenario.Proto
{
    /// <summary>The encoding of a serialized <c>Payload</c>.</summary>
    public enum PayloadFormat
    {
        /// <summary>Protobuf binary wire format.</summary>
        Binary = 0,

        /// <summary>ProtoJSON (UTF-8).</summary>
        Json = 1,

        /// <summary>YAML (UTF-8), restricted as described in docs/specification.md, read as ProtoJSON.</summary>
        Yaml = 2,
    }
}
