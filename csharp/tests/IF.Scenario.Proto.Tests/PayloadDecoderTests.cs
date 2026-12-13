// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Text;
using IF.Scenario.Proto.Baseline.V1Development;
using IF.Scenario.Proto.Internal;
using Xunit;

namespace IF.Scenario.Proto.Tests
{
    /// <summary>
    /// Small hand-written cases for each rule. The conformance vectors are the cross-language contract; these
    /// pin the C# behaviour and its refusal codes.
    /// </summary>
    public class PayloadDecoderTests
    {
        private static PayloadDecodeResult Json(string json) =>
            PayloadDecoder.DecodeStrict(Encoding.UTF8.GetBytes(json), PayloadFormat.Json);

        private static PayloadDecodeResult Yaml(string yaml) =>
            PayloadDecoder.DecodeStrict(Encoding.UTF8.GetBytes(yaml), PayloadFormat.Yaml);

        private static PayloadDecodeResult Binary(params byte[] bytes) =>
            PayloadDecoder.DecodeStrict(bytes, PayloadFormat.Binary);

        private static void AssertRefused(PayloadDecodeResult result, RefusalCode expected)
        {
            Assert.True(result.IsRefused, "Expected a refusal (" + expected + "), got " + result + ".");
            Assert.Equal(expected, result.Code);
            Assert.False(string.IsNullOrEmpty(result.Reason));
        }

        // Binary

        [Fact]
        public void Binary_minimal_graph_is_accepted()
        {
            // Payload { baseline: Graph { name: "g" } }
            PayloadDecodeResult result = Binary(0x0A, 0x03, 0x0A, 0x01, (byte)'g');
            Assert.True(result.IsAccepted, result.ToString());
            Assert.Equal("g", result.Payload!.Baseline.Name);
        }

        [Fact]
        public void Binary_empty_chaos_is_accepted()
        {
            // Payload { baseline: Graph { name: "g" }, chaos: {} } with field 3 as wire type 2, length 0.
            PayloadDecodeResult result = Binary(0x0A, 0x03, 0x0A, 0x01, (byte)'g', 0x1A, 0x00);
            Assert.True(result.IsAccepted, result.ToString());
            Assert.NotNull(result.Payload!.Chaos);
        }

        [Fact]
        public void Binary_empty_graph_is_accepted()
        {
            // Payload { baseline: Graph {} }: field 1 present with length 0.
            PayloadDecodeResult result = Binary(0x0A, 0x00);
            Assert.True(result.IsAccepted, result.ToString());
            Assert.NotNull(result.Payload!.Baseline);
        }

        [Fact]
        public void Binary_missing_baseline_is_refused()
        {
            AssertRefused(Binary(), RefusalCode.BaselineMissing);
            AssertRefused(Binary(0x1A, 0x00), RefusalCode.BaselineMissing);
            // Payload { traffic: Traffic {} } only.
            AssertRefused(Binary(0x12, 0x00), RefusalCode.BaselineMissing);
        }

        [Fact]
        public void Binary_chaos_twice_is_refused()
        {
            AssertRefused(Binary(0x0A, 0x00, 0x1A, 0x00, 0x1A, 0x00), RefusalCode.ChaosRepeated);
            // Empty, then non-empty (Chaos { name: "x" }): Google.Protobuf would merge the two.
            AssertRefused(Binary(0x0A, 0x00, 0x1A, 0x00, 0x1A, 0x03, 0x0A, 0x01, (byte)'x'), RefusalCode.ChaosRepeated);
        }

        [Fact]
        public void Binary_chaos_with_bytes_that_decode_to_empty_is_refused()
        {
            // Field 3 holding Chaos { name: "" } spelled out: two bytes that decode to an empty chaos.
            AssertRefused(Binary(0x0A, 0x00, 0x1A, 0x02, 0x0A, 0x00), RefusalCode.EmptyChaosSpelling);
        }

        [Fact]
        public void Binary_non_empty_chaos_is_accepted()
        {
            PayloadDecodeResult result = Binary(0x0A, 0x00, 0x1A, 0x03, 0x0A, 0x01, (byte)'x');
            Assert.True(result.IsAccepted, result.ToString());
            Assert.Equal("x", result.Payload!.Chaos.Name);
        }

        [Fact]
        public void Binary_unknown_field_at_top_level_is_refused()
        {
            // Field 4, varint 1.
            AssertRefused(Binary(0x20, 0x01), RefusalCode.UnknownField);
        }

        [Fact]
        public void Binary_unknown_field_inside_the_graph_is_refused()
        {
            // Payload { baseline: Graph { field 99: varint 1 } }
            AssertRefused(Binary(0x0A, 0x03, 0x98, 0x06, 0x01), RefusalCode.UnknownField);
        }

        [Fact]
        public void Binary_known_field_with_the_wrong_wire_type_is_refused()
        {
            // Payload.baseline (a message) sent as varint 1.
            AssertRefused(Binary(0x08, 0x01), RefusalCode.UnknownField);
        }

        [Fact]
        public void Binary_truncated_input_is_refused()
        {
            AssertRefused(Binary(0x0A, 0x05, 0x0A), RefusalCode.MalformedBinary);
        }

        // JSON

        [Fact]
        public void Json_minimal_graph_is_accepted()
        {
            PayloadDecodeResult result = Json("{\"baseline\":{\"name\":\"g\"}}");
            Assert.True(result.IsAccepted, result.ToString());
            Assert.Equal("g", result.Payload!.Baseline.Name);
        }

        [Fact]
        public void Json_proto_names_are_accepted()
        {
            PayloadDecodeResult result = Json("{\"baseline\":{\"calls\":[{\"id\":\"c\",\"from\":{\"service_id\":\"a\",\"operation_id\":\"o\"}}]}}");
            Assert.True(result.IsAccepted, result.ToString());
            Assert.Equal("a", result.Payload!.Baseline.Calls[0].From.ServiceId);
        }

        [Fact]
        public void Json_chaos_is_accepted()
        {
            PayloadDecodeResult result = Json(
                "{\"baseline\":{\"name\":\"g\"},\"chaos\":{\"name\":\"outage\",\"faults\":[{\"target\":{\"serviceId\":\"s\"},\"statusCode\":\"STATUS_CODE_ERROR\",\"attributes\":[{\"key\":\"error.type\",\"value\":{\"stringValue\":\"timeout\"}}]}]}}");
            Assert.True(result.IsAccepted, result.ToString());
            Assert.Single(result.Payload!.Chaos.Faults);
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"traffic\":{\"requestsPerSecond\":1}}")]
        [InlineData("{\"baseline\":null}")]
        [InlineData("{\"baseline\":null,\"chaos\":{}}")]
        public void Json_missing_baseline_is_refused(string json)
        {
            AssertRefused(Json(json), RefusalCode.BaselineMissing);
        }

        [Fact]
        public void Json_empty_graph_is_accepted()
        {
            PayloadDecodeResult result = Json("{\"baseline\":{}}");
            Assert.True(result.IsAccepted, result.ToString());
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{ \n }")]
        public void Json_empty_chaos_object_is_accepted(string chaos)
        {
            PayloadDecodeResult result = Json("{\"baseline\":{\"name\":\"g\"},\"chaos\":" + chaos + "}");
            Assert.True(result.IsAccepted, result.ToString());
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{\"faults\":[]}")]
        [InlineData("{\"name\":\"\"}")]
        [InlineData("{\"sources\":[],\"name\":\"\"}")]
        [InlineData("{\"graph\":null}")]
        public void Json_empty_chaos_spelled_other_than_braces_is_refused(string chaos)
        {
            AssertRefused(Json("{\"baseline\":{\"name\":\"g\"},\"chaos\":" + chaos + "}"), RefusalCode.EmptyChaosSpelling);
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("\"x\"")]
        [InlineData("0")]
        public void Json_chaos_that_is_not_an_object_is_refused(string chaos)
        {
            AssertRefused(Json("{\"baseline\":{\"name\":\"g\"},\"chaos\":" + chaos + "}"), RefusalCode.MalformedJson);
        }

        [Fact]
        public void Json_chaos_with_only_a_graph_pin_is_accepted()
        {
            // The pin has presence, so the chaos is not empty.
            PayloadDecodeResult result = Json("{\"baseline\":{\"name\":\"g\"},\"chaos\":{\"graph\":{}}}");
            Assert.True(result.IsAccepted, result.ToString());
        }

        [Fact]
        public void Json_unknown_field_is_refused()
        {
            AssertRefused(Json("{\"baseline\":{\"name\":\"g\",\"colour\":\"red\"}}"), RefusalCode.UnknownField);
        }

        [Fact]
        public void Json_duplicate_key_is_refused()
        {
            AssertRefused(Json("{\"baseline\":{\"name\":\"g\",\"name\":\"h\"}}"), RefusalCode.DuplicateKey);
        }

        [Fact]
        public void Json_field_set_through_both_names_is_refused()
        {
            AssertRefused(
                Json("{\"baseline\":{\"calls\":[{\"from\":{\"serviceId\":\"a\",\"service_id\":\"b\"}}]}}"),
                RefusalCode.DuplicateField);
        }

        [Fact]
        public void Json_two_oneof_members_are_refused()
        {
            AssertRefused(
                Json("{\"chaos\":{\"faults\":[{\"target\":{\"callId\":\"c\",\"serviceId\":\"s\"}}]}}"),
                RefusalCode.MultipleOneofMembers);
        }

        [Fact]
        public void Json_wrong_value_type_is_refused()
        {
            AssertRefused(Json("{\"baseline\":{\"name\":7}}"), RefusalCode.MalformedJson);
        }

        [Fact]
        public void Json_invalid_utf8_is_refused()
        {
            byte[] bytes = { (byte)'{', (byte)'"', 0xC3, 0x28, (byte)'"', (byte)':', (byte)'1', (byte)'}' };
            AssertRefused(PayloadDecoder.DecodeStrict(bytes, PayloadFormat.Json), RefusalCode.InvalidUtf8);
        }

        // YAML

        [Fact]
        public void Yaml_graph_is_accepted()
        {
            PayloadDecodeResult result = Yaml(
                "baseline:\n"
                + "  name: g\n"
                + "  calls:\n"
                + "    - id: c\n"
                + "      timeout: 1.5s\n"
                + "      retries: 3\n");
            Assert.True(result.IsAccepted, result.ToString());
            Assert.Equal(3u, result.Payload!.Baseline.Calls[0].Retries);
        }

        [Fact]
        public void Yaml_alias_is_refused()
        {
            AssertRefused(Yaml("baseline:\n  name: &n g\ntraffic:\n  roots:\n    - operation: {serviceId: *n}\n"), RefusalCode.YamlAnchorOrAlias);
        }

        [Fact]
        public void Yaml_unknown_field_is_refused()
        {
            AssertRefused(Yaml("baseline:\n  name: g\n  colour: red\n"), RefusalCode.UnknownField);
        }

        [Fact]
        public void Yaml_null_chaos_and_null_baseline_are_refused()
        {
            AssertRefused(Yaml("baseline:\n  name: g\nchaos:\n"), RefusalCode.EmptyChaosSpelling);
            AssertRefused(Yaml("baseline:\n  name: g\nchaos: ~\n"), RefusalCode.EmptyChaosSpelling);
            AssertRefused(Yaml("baseline:\ntraffic:\n  requestsPerSecond: 1\n"), RefusalCode.BaselineMissing);
        }

        [Fact]
        public void Yaml_tags_extra_documents_and_a_byte_order_mark_are_refused()
        {
            AssertRefused(Yaml("baseline:\n  name: !!str g\n"), RefusalCode.YamlTag);
            AssertRefused(Yaml("baseline:\n  name: ! g\n"), RefusalCode.YamlTag);
            AssertRefused(Yaml("baseline:\n  name: g\n---\n{}\n"), RefusalCode.MalformedYaml);
            AssertRefused(Yaml("\uFEFFbaseline:\n  name: g\n"), RefusalCode.MalformedYaml);
        }

        [Fact]
        public void Yaml_plain_scalars_follow_the_core_schema()
        {
            PayloadDecodeResult result = Yaml("baseline:\n  name: 2001-02-03\n  calls:\n    - id: 1_000\n      retries: 010\n");
            Assert.True(result.IsAccepted, result.ToString());
            Assert.Equal("2001-02-03", result.Payload!.Baseline.Name);
            Assert.Equal("1_000", result.Payload!.Baseline.Calls[0].Id);
            Assert.Equal(10u, result.Payload!.Baseline.Calls[0].Retries);
        }

        // Baseline meaning, every format

        [Theory]
        [InlineData("error.type", RefusalCode.BaselineForbiddenAttribute)]
        [InlineData("http.response.status_code", RefusalCode.BaselineForbiddenAttribute)]
        [InlineData("rpc.grpc.status_code", RefusalCode.BaselineForbiddenAttribute)]
        [InlineData("exception.message", RefusalCode.BaselineForbiddenAttribute)]
        [InlineData("otel.status_code", RefusalCode.BaselineSetsSpanStatus)]
        [InlineData("otel.status_description", RefusalCode.BaselineSetsSpanStatus)]
        [InlineData("exception.type", RefusalCode.BaselineForbiddenAttribute)]
        public void Baseline_attribute_bans_apply_in_every_attribute_list(string key, RefusalCode expected)
        {
            string attr = "[{\"key\":\"" + key + "\",\"value\":{\"stringValue\":\"x\"}}]";

            AssertRefused(Json("{\"baseline\":{\"attributes\":" + attr + "}}"), expected);
            AssertRefused(Json("{\"baseline\":{\"services\":[{\"id\":\"s\",\"resource\":{\"attributes\":" + attr + "}}]}}"), expected);
            AssertRefused(Json("{\"baseline\":{\"services\":[{\"id\":\"s\",\"operations\":[{\"id\":\"o\",\"attributes\":" + attr + "}]}]}}"), expected);
            AssertRefused(Json("{\"baseline\":{\"calls\":[{\"id\":\"c\",\"attributes\":" + attr + "}]}}"), expected);
        }

        [Theory]
        [InlineData("http.route")]
        [InlineData("rpc.method")]
        [InlineData("exception")]
        [InlineData("error")]
        [InlineData("server.address")]
        public void Ordinary_baseline_attributes_are_allowed(string key)
        {
            Assert.Null(BaselineRules.Classify(key));
            PayloadDecodeResult result = Json("{\"baseline\":{\"attributes\":[{\"key\":\"" + key + "\",\"value\":{\"stringValue\":\"x\"}}]}}");
            Assert.True(result.IsAccepted, result.ToString());
        }

        [Fact]
        public void A_banned_key_inside_a_kvlist_value_is_data()
        {
            PayloadDecodeResult result = Json(
                "{\"baseline\":{\"attributes\":[{\"key\":\"app.labels\",\"value\":{\"kvlistValue\":{\"values\":[{\"key\":\"error.type\",\"value\":{\"stringValue\":\"x\"}}]}}}]}}");
            Assert.True(result.IsAccepted, result.ToString());
        }

        [Fact]
        public void Banned_keys_are_allowed_in_chaos()
        {
            PayloadDecodeResult result = Json(
                "{\"baseline\":{\"name\":\"g\"},\"chaos\":{\"faults\":[{\"attributes\":[{\"key\":\"otel.status_code\",\"value\":{\"stringValue\":\"ERROR\"}}]}]}}");
            Assert.True(result.IsAccepted, result.ToString());
        }

        [Fact]
        public void Undefined_format_is_refused_not_thrown()
        {
            AssertRefused(PayloadDecoder.DecodeStrict(Array.Empty<byte>(), (PayloadFormat)42), RefusalCode.UnsupportedFormat);
        }

        // Digest

        [Fact]
        public void Graph_digest_of_a_minimal_graph()
        {
            var graph = new Graph { Name = "g" };
            Assert.Equal("{\"name\":\"g\"}", Encoding.UTF8.GetString(GraphDigest.CanonicalBytes(graph)));
            Assert.Equal("7199022fdf9d7b64721ee7325ef2763aad707b9fceea9d58f3d076c56829c408", GraphDigest.Compute(graph));
        }

        /// <remarks>
        /// Google.Protobuf and Go protojson both write a Duration with 0, 3, 6 or 9 fractional digits, so 1.5s is
        /// "1.500s". scenario-proto-go pins the same canonical form and digest (decoder.TestGraphDigestPinned).
        /// </remarks>
        [Fact]
        public void Graph_digest_sorts_keys_and_formats_durations()
        {
            PayloadDecodeResult result = Json("{\"baseline\":{\"name\":\"g\",\"calls\":[{\"timeout\":\"1.5s\",\"retries\":3,\"id\":\"c\"}]}}");
            Assert.True(result.IsAccepted, result.ToString());

            Graph graph = result.Payload!.Baseline;
            Assert.Equal(
                "{\"calls\":[{\"id\":\"c\",\"retries\":3,\"timeout\":\"1.500s\"}],\"name\":\"g\"}",
                Encoding.UTF8.GetString(GraphDigest.CanonicalBytes(graph)));
            Assert.Equal("b5a441e31ad706a8da12dd73db7af81dfdab687a3d2a96dfe57449ad103c96e5", GraphDigest.Compute(graph));
        }

        [Fact]
        public void Graph_digest_is_the_same_for_every_format()
        {
            PayloadDecodeResult fromJson = Json("{\"baseline\":{\"name\":\"g\"}}");
            PayloadDecodeResult fromYaml = Yaml("baseline:\n  name: g\n");
            PayloadDecodeResult fromBinary = Binary(0x0A, 0x03, 0x0A, 0x01, (byte)'g');

            string expected = GraphDigest.Compute(fromJson.Payload!.Baseline);
            Assert.Equal(expected, GraphDigest.Compute(fromYaml.Payload!.Baseline));
            Assert.Equal(expected, GraphDigest.Compute(fromBinary.Payload!.Baseline));
        }
    }
}
