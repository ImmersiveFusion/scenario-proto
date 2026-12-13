// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using IF.Scenario.Proto.Internal;
using Xunit;

namespace IF.Scenario.Proto.Tests
{
    /// <summary>The restricted YAML reader and its conversion to JSON, on their own.</summary>
    public class StrictYamlToJsonTests
    {
        private const int Depth = 100;

        private static string ToJson(string yaml) => Encoding.UTF8.GetString(StrictYamlToJson.Convert(yaml, Depth));

        [Theory]
        [InlineData("a: 1", "{\"a\":1}")]
        [InlineData("a: -42", "{\"a\":-42}")]
        [InlineData("a: +7", "{\"a\":7}")]
        [InlineData("a: 0o17", "{\"a\":15}")]
        [InlineData("a: 0x1F", "{\"a\":31}")]
        [InlineData("a: 18446744073709551615", "{\"a\":18446744073709551615}")]
        [InlineData("a: 1.5", "{\"a\":1.5}")]
        [InlineData("a: .5", "{\"a\":0.5}")]
        [InlineData("a: -.5", "{\"a\":-0.5}")]
        [InlineData("a: 1.", "{\"a\":1}")]
        [InlineData("a: 1e3", "{\"a\":1e3}")]
        [InlineData("a: .inf", "{\"a\":\"Infinity\"}")]
        [InlineData("a: -.Inf", "{\"a\":\"-Infinity\"}")]
        [InlineData("a: .nan", "{\"a\":\"NaN\"}")]
        [InlineData("a: true", "{\"a\":true}")]
        [InlineData("a: FALSE", "{\"a\":false}")]
        [InlineData("a: yes", "{\"a\":\"yes\"}")]
        [InlineData("a: ~", "{\"a\":null}")]
        [InlineData("a:", "{\"a\":null}")]
        [InlineData("a: null", "{\"a\":null}")]
        [InlineData("a: \"1\"", "{\"a\":\"1\"}")]
        [InlineData("a: 'true'", "{\"a\":\"true\"}")]
        [InlineData("a: 1.500s", "{\"a\":\"1.500s\"}")]
        [InlineData("a: [1, b, {c: d}]", "{\"a\":[1,\"b\",{\"c\":\"d\"}]}")]
        [InlineData("a:\n  - x: 1\n  - x: 2\nb: {}", "{\"a\":[{\"x\":1},{\"x\":2}],\"b\":{}}")]
        [InlineData("a: |\n  line\n", "{\"a\":\"line\\n\"}")]
        [InlineData("# comment\na: 1 # trailing\n", "{\"a\":1}")]
        [InlineData("a: 010", "{\"a\":10}")]
        [InlineData("a: 007.5", "{\"a\":7.5}")]
        [InlineData("a: 1_000", "{\"a\":\"1_000\"}")]
        [InlineData("a: 0b101", "{\"a\":\"0b101\"}")]
        [InlineData("a: 2001-12-14", "{\"a\":\"2001-12-14\"}")]
        [InlineData("a: hi! there", "{\"a\":\"hi! there\"}")]
        [InlineData("1: a\n~: b", "{\"1\":\"a\",\"~\":\"b\"}")]
        [InlineData("'<<': 1", "{\"<<\":1}")]
        public void Converts_core_schema_yaml_to_json(string yaml, string expectedJson)
        {
            Assert.Equal(expectedJson, ToJson(yaml));
        }

        [Theory]
        [InlineData("a: &x 1\nb: 2", RefusalCode.YamlAnchorOrAlias)]
        [InlineData("a: &x 1\nb: *x", RefusalCode.YamlAnchorOrAlias)]
        [InlineData("base: {k: 1}\nderived:\n  <<: {k: 2}", RefusalCode.YamlMergeKey)]
        [InlineData("a: 1\na: 2", RefusalCode.YamlDuplicateKey)]
        [InlineData("a: 1\n\"a\": 2", RefusalCode.YamlDuplicateKey)]
        [InlineData("outer:\n  x: 1\n  x: 2", RefusalCode.YamlDuplicateKey)]
        [InlineData("a: !!str 1", RefusalCode.YamlTag)]
        [InlineData("a: !custom x", RefusalCode.YamlTag)]
        [InlineData("a: ! x", RefusalCode.YamlTag)]
        [InlineData("a: !!map {b: 1}", RefusalCode.YamlTag)]
        [InlineData("!!str k: v", RefusalCode.YamlTag)]
        [InlineData("a: 1\n---\n{}", RefusalCode.MalformedYaml)]
        [InlineData("%YAML 1.2\n---\na: 1", RefusalCode.YamlDirective)]
        [InlineData("%YAML 1.1\n---\na: 1", RefusalCode.YamlDirective)]
        [InlineData("\n# comment\n%TAG !e! tag:example.com,2000:\n---\na: 1", RefusalCode.YamlDirective)]
        [InlineData("? [a, b]\n: 1", RefusalCode.YamlComplexKey)]
        [InlineData("a: 1\n---\nb: 2", RefusalCode.MalformedYaml)]
        [InlineData("", RefusalCode.MalformedYaml)]
        [InlineData("a: [1, 2", RefusalCode.MalformedYaml)]
        public void Refuses_what_the_strict_rule_forbids(string yaml, RefusalCode expected)
        {
            var ex = Assert.Throws<RefusalException>(() => StrictYamlToJson.Convert(yaml, Depth));
            Assert.Equal(expected, ex.Code);
        }

        [Fact]
        public void Refuses_nesting_past_the_limit()
        {
            Assert.Equal("[[[]]]", Encoding.UTF8.GetString(StrictYamlToJson.Convert("[[[]]]", 3)));

            var ex = Assert.Throws<RefusalException>(() => StrictYamlToJson.Convert("[[[[]]]]", 3));
            Assert.Equal(RefusalCode.TooDeep, ex.Code);
        }
    }
}
