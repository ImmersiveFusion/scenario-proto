// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Linq;
using System.Text;
using IF.Scenario.Proto.Internal;
using Xunit;

namespace IF.Scenario.Proto.Tests
{
    /// <summary>
    /// The value rules, spellings and limits (docs/specification.md, "Values" and "Limits for readers"). Each case
    /// mirrors decoder.TestValues in scenario-proto-go, so the two readers are held to the same answers.
    /// </summary>
    public class ValueRulesTests
    {
        private static PayloadDecodeResult Json(string json) =>
            PayloadDecoder.DecodeStrict(Encoding.UTF8.GetBytes(json), PayloadFormat.Json);

        private static PayloadDecodeResult Yaml(string yaml) =>
            PayloadDecoder.DecodeStrict(Encoding.UTF8.GetBytes(yaml), PayloadFormat.Yaml);

        private static PayloadDecodeResult Binary(params byte[] bytes) =>
            PayloadDecoder.DecodeStrict(bytes, PayloadFormat.Binary);

        private static string Op(string kind) =>
            "{\"baseline\":{\"services\":[{\"id\":\"a\",\"operations\":[{\"id\":\"o\"" + kind + "}]}]}}";

        private static string Attr(string value) =>
            "{\"baseline\":{\"attributes\":[{\"key\":\"k\",\"value\":" + value + "}]}}";

        private static string Traffic(string traffic) =>
            "{\"baseline\":{},\"traffic\":" + traffic + "}";

        private static string Nest(int n, string inner) =>
            Attr(string.Concat(Enumerable.Repeat("{\"arrayValue\":{\"values\":[", n)) + inner + string.Concat(Enumerable.Repeat("]}}", n)));

        private static void Accepted(PayloadDecodeResult result)
        {
            Assert.True(result.IsAccepted, result.ToString());
            Assert.Equal(64, GraphDigest.Compute(result.Payload!.Baseline).Length);
        }

        private static void Refused(PayloadDecodeResult result, RefusalCode code)
        {
            Assert.True(result.IsRefused, "Expected a refusal (" + code + "), got " + result + ".");
            Assert.Equal(code, result.Code);
        }

        [Theory]
        [InlineData(",\"kind\":\"SPAN_KIND_SERVER\"")]
        [InlineData(",\"kind\":\"SPAN_KIND_CONSUMER\"")]
        [InlineData(",\"kind\":\"SPAN_KIND_INTERNAL\"")]
        public void Server_consumer_and_internal_kinds_are_accepted(string kind) => Accepted(Json(Op(kind)));

        [Theory]
        [InlineData("")]
        [InlineData(",\"kind\":\"SPAN_KIND_UNSPECIFIED\"")]
        [InlineData(",\"kind\":\"SPAN_KIND_CLIENT\"")]
        [InlineData(",\"kind\":4")]
        [InlineData(",\"kind\":99")]
        public void Other_operation_kinds_are_refused(string kind) => Refused(Json(Op(kind)), RefusalCode.InvalidValue);

        [Fact]
        public void An_unknown_enum_number_in_binary_is_refused()
        {
            // Graph{services: [Service{id: "a", operations: [Operation{kind: 99}]}]}
            Refused(Binary(0x0A, 0x09, 0x12, 0x07, 0x0A, 0x01, (byte)'a', 0x1A, 0x02, 0x10, 0x63), RefusalCode.InvalidValue);
        }

        [Theory]
        [InlineData("{\"intValue\":9007199254740992}", true)]
        [InlineData("{\"intValue\":\"9007199254740993\"}", true)]
        [InlineData("{\"intValue\":9007199254740993}", false)]
        [InlineData("{\"intValue\":-9007199254740993}", false)]
        [InlineData("{\"intValue\":1e16}", false)]
        [InlineData("{\"intValue\":1e999999999}", false)]
        [InlineData("{\"intValue\":1e-400}", false)]
        [InlineData("{\"intValue\":1e-9999999999}", false)]
        [InlineData("{\"intValue\":1.5}", false)]
        [InlineData("{\"intValue\":150e-1}", true)]
        [InlineData("{\"bytesValue\":\"aGk=\"}", true)]
        [InlineData("{\"bytesValue\":\"aGk\"}", false)]
        [InlineData("{\"bytesValue\":\"-_8=\"}", false)]
        [InlineData("{\"stringValueStrindex\":3}", false)]
        [InlineData("{\"stringValueStrindex\":0}", false)]
        [InlineData("{\"kvlistValue\":{\"values\":[{\"key\":\"n\",\"keyStrindex\":2}]}}", false)]
        public void Attribute_value_spellings(string value, bool accept)
        {
            PayloadDecodeResult result = Json(Attr(value));
            if (accept)
            {
                Accepted(result);
            }
            else
            {
                Refused(result, RefusalCode.InvalidValue);
            }
        }

        [Fact]
        public void Key_strindex_and_an_empty_key_are_refused()
        {
            Refused(Json("{\"baseline\":{\"attributes\":[{\"key\":\"k\",\"keyStrindex\":5,\"value\":{\"stringValue\":\"x\"}}]}}"), RefusalCode.InvalidValue);
            Refused(Json("{\"baseline\":{\"attributes\":[{\"key\":\"\",\"value\":{\"stringValue\":\"x\"}}]}}"), RefusalCode.BaselineForbiddenAttribute);
        }

        [Theory]
        [InlineData("{\"requestsPerSecond\":0}", true)]
        [InlineData("{\"requestsPerSecond\":-5}", false)]
        [InlineData("{\"requestsPerSecond\":\"NaN\"}", false)]
        [InlineData("{\"duration\":\"1.5s\"}", true)]
        [InlineData("{\"duration\":\"0s\"}", true)]
        [InlineData("{\"duration\":\"315576000000s\"}", true)]
        [InlineData("{\"duration\":\"315576000001s\"}", false)]
        [InlineData("{\"duration\":\"-5s\"}", false)]
        [InlineData("{\"duration\":\"+1s\"}", false)]
        [InlineData("{\"duration\":\".5s\"}", false)]
        [InlineData("{\"duration\":\"1.s\"}", false)]
        [InlineData("{\"duration\":\"01s\"}", false)]
        [InlineData("{\"duration\":\"1.0000000001s\"}", false)]
        [InlineData("{\"duration\":\"1s\\n\"}", false)]
        [InlineData("{\"duration\":\"-0s\"}", true)]
        [InlineData("{\"duration\":\"315576000000.999999999s\"}", true)]
        [InlineData("{\"roots\":[{\"weight\":1e-400}]}", false)]
        [InlineData("{\"roots\":[{\"weight\":7.0}]}", true)]
        public void Traffic_values(string traffic, bool accept)
        {
            PayloadDecodeResult result = Json(Traffic(traffic));
            if (accept)
            {
                Accepted(result);
            }
            else
            {
                Assert.True(result.IsRefused, result.ToString());
                Assert.True(
                    result.Code == RefusalCode.InvalidValue || result.Code == RefusalCode.MalformedJson,
                    "Expected InvalidValue (or MalformedJson for a Duration Google.Protobuf itself rejects), got " + result + ".");
            }
        }

        [Fact]
        public void Infinite_requests_per_second_in_yaml_is_refused() =>
            Refused(Yaml("baseline: {}\ntraffic: {requestsPerSecond: .inf}\n"), RefusalCode.InvalidValue);

        [Fact]
        public void Binary_durations_must_be_normalized_and_not_negative()
        {
            // Traffic{duration: Duration{seconds: 1, nanos: 1000000000}}
            Refused(Binary(0x0A, 0x00, 0x12, 0x0A, 0x1A, 0x08, 0x08, 0x01, 0x10, 0x80, 0x94, 0xEB, 0xDC, 0x03), RefusalCode.InvalidValue);

            // Traffic{duration: Duration{nanos: -1}}
            Refused(Binary(0x0A, 0x00, 0x12, 0x0D, 0x1A, 0x0B, 0x10, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x01), RefusalCode.InvalidValue);
        }

        [Fact]
        public void Depth_64_is_accepted_and_65_is_refused()
        {
            Accepted(Json(Nest(30, "{\"stringValue\":\"x\"}")));
            Refused(Json(Nest(30, "{\"arrayValue\":{}}")), RefusalCode.TooDeep);
        }

        [Fact]
        public void Input_past_1_MiB_is_refused()
        {
            const string frame = "{\"baseline\":{\"name\":\"\"}}";
            string Filler(int n) => "{\"baseline\":{\"name\":\"" + new string('a', n - frame.Length) + "\"}}";

            Accepted(Json(Filler(PayloadDecoder.MaxInputBytes)));
            Refused(Json(Filler(PayloadDecoder.MaxInputBytes + 1)), RefusalCode.InputTooLarge);
        }

        [Theory]
        [InlineData("baseline: {name: a\u0085b}\n")]
        [InlineData("baseline: {name: \"a\u2028b\"}\n")]
        [InlineData("baseline: {} # \u2029\n")]
        public void Yaml_nel_ls_and_ps_are_refused(string yaml) => Refused(Yaml(yaml), RefusalCode.MalformedYaml);

        [Theory]
        [InlineData("0", true)]
        [InlineData("-0", true)]
        [InlineData("0e-999999999999", true)]
        [InlineData("1.0", true)]
        [InlineData("1e3", true)]
        [InlineData("150e-1", true)]
        [InlineData("123.4500e2", true)]
        [InlineData("1.5", false)]
        [InlineData("1e-400", false)]
        [InlineData("1e-9999999999", false)]
        [InlineData("123.45e1", false)]
        [InlineData("1e99999999999", true)]
        public void Whole_number_test_matches_the_go_reader(string number, bool whole) =>
            Assert.Equal(whole, ProtoJsonFieldCheck.IsWholeNumber(number));

        [Theory]
        [InlineData("%YAML 1.2\n---\nbaseline: {}\n")]
        [InlineData("# c\n%TAG !e! tag:example.com,2000:\n---\nbaseline: {}\n")]
        public void Yaml_directives_are_refused(string yaml) => Refused(Yaml(yaml), RefusalCode.YamlDirective);

        [Fact]
        public void Binary_chaos_must_be_in_its_shortest_form()
        {
            // An overlong tag (9a 00) and an overlong length (80 00) for an empty chaos.
            Refused(Binary(0x0A, 0x00, 0x9A, 0x00, 0x00), RefusalCode.ChaosNotMinimal);
            Refused(Binary(0x0A, 0x00, 0x1A, 0x80, 0x00), RefusalCode.ChaosNotMinimal);
        }

        [Fact]
        public void Binary_strings_must_be_utf8()
        {
            // Graph{name: "\xff"}
            Refused(Binary(0x0A, 0x03, 0x0A, 0x01, 0xFF), RefusalCode.InvalidUtf8);
        }

        [Theory]
        [InlineData("0", true)]
        [InlineData("-0", true)]
        [InlineData("1e3", true)]
        [InlineData("9007199254740992", true)]
        [InlineData("9007199254740992.000", true)]
        [InlineData("9007199254740993", false)]
        [InlineData("9007199254740992.0001", false)]
        [InlineData("9007199254740991.9999", true)]
        [InlineData("900719925474099.2e1", true)]
        [InlineData("900719925474099.3e1", false)]
        [InlineData("1e15", true)]
        [InlineData("1e16", false)]
        [InlineData("0.00001e20", true)]
        [InlineData("0.00001e21", false)]
        [InlineData("1e999999999", false)]
        [InlineData("1e-999999999", true)]
        [InlineData("0e999999999", true)]
        public void Exact_integer_test_matches_the_go_reader(string number, bool exact) =>
            Assert.Equal(exact, ProtoJsonFieldCheck.IsExactInteger(number));
    }
}
