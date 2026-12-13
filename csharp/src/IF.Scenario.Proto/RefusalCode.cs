// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

namespace IF.Scenario.Proto
{
    /// <summary>Why <see cref="PayloadDecoder.DecodeStrict"/> refused an input.</summary>
    public enum RefusalCode
    {
        /// <summary>The format argument is not a defined <see cref="PayloadFormat"/>.</summary>
        UnsupportedFormat = 1,

        /// <summary>The input is not valid UTF-8 (JSON and YAML only).</summary>
        InvalidUtf8 = 2,

        /// <summary>Messages nest deeper than <see cref="PayloadDecoder.MaxDepth"/> levels, or the JSON or YAML text
        /// deeper than <see cref="PayloadDecoder.MaxTextNesting"/>.</summary>
        TooDeep = 3,

        /// <summary>The input is larger than <see cref="PayloadDecoder.MaxInputBytes"/>.</summary>
        InputTooLarge = 4,

        /// <summary>The binary input is not a well-formed protobuf message.</summary>
        MalformedBinary = 10,

        /// <summary>A field number, or a wire type for a known field number, that the schema does not define, at any depth.</summary>
        UnknownField = 11,

        /// <summary>The JSON input is not well-formed JSON, or is not a valid ProtoJSON <c>Payload</c>.</summary>
        MalformedJson = 20,

        /// <summary>A JSON object repeats a key.</summary>
        DuplicateKey = 21,

        /// <summary>A JSON object sets one field twice, through its proto name and its JSON name.</summary>
        DuplicateField = 22,

        /// <summary>A JSON object sets more than one member of a oneof.</summary>
        MultipleOneofMembers = 23,

        /// <summary>The YAML input is not well-formed YAML, or is not a single document.</summary>
        MalformedYaml = 30,

        /// <summary>The YAML input uses an anchor or an alias.</summary>
        YamlAnchorOrAlias = 31,

        /// <summary>The YAML input uses a merge key (<c>&lt;&lt;</c>).</summary>
        YamlMergeKey = 32,

        /// <summary>A YAML mapping repeats a key.</summary>
        YamlDuplicateKey = 33,

        /// <summary>The YAML input uses an explicit tag.</summary>
        YamlTag = 34,

        /// <summary>A YAML mapping key is not a scalar.</summary>
        YamlComplexKey = 35,

        /// <summary>The YAML input holds a directive, such as <c>%YAML</c> or <c>%TAG</c>.</summary>
        YamlDirective = 36,

        /// <summary>A baseline attribute uses a key that only chaos may set, such as <c>error.type</c>.</summary>
        BaselineForbiddenAttribute = 40,

        /// <summary>The baseline sets span status, through <c>otel.status_code</c> or <c>otel.status_description</c>.</summary>
        BaselineSetsSpanStatus = 41,

        /// <summary>The payload has no baseline graph: binary field 1 absent, or <c>baseline</c> absent or null.</summary>
        BaselineMissing = 42,

        /// <summary>Binary Payload field 3 (chaos) occurs more than once.</summary>
        ChaosRepeated = 50,

        /// <summary>An empty chaos spelled other than absent, <c>{}</c> or binary field 3 with length 0, such as
        /// <c>"chaos": null</c> or <c>{"faults": []}</c>.</summary>
        EmptyChaosSpelling = 51,

        /// <summary>Binary Payload field 3 (chaos) has a tag or a length that is not in its shortest varint form.</summary>
        ChaosNotMinimal = 52,

        /// <summary>A value the rule does not allow: a Duration that is negative, out of range, not normalized or not
        /// in its one JSON spelling; an enum number the schema does not define; an <c>Operation.kind</c> other than
        /// SERVER, CONSUMER or INTERNAL; a non-finite or negative <c>requests_per_second</c>; a 64-bit integer written
        /// as a JSON number above 2^53; bytes that are not standard padded base64; or a set <c>key_strindex</c> or
        /// <c>string_value_strindex</c>.</summary>
        InvalidValue = 60,

        /// <summary>The decoder failed in a way it did not expect. It fails closed: the input is refused.</summary>
        InternalError = 99,
    }
}
