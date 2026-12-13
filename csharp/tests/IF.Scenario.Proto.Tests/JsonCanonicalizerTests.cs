// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using Xunit;

namespace IF.Scenario.Proto.Tests
{
    /// <summary>RFC 8785 examples (sections 3.2.2 and 3.2.3, appendix B) and the refusals JCS requires.</summary>
    public class JsonCanonicalizerTests
    {
        [Fact]
        public void Rfc8785_section_3_2_2_example()
        {
            const string input = "{\n"
                + "  \"numbers\": [333333333.33333329, 1E30, 4.50, 2e-3, 0.000000000000000000000000001],\n"
                + "  \"string\": \"\\u20ac$\\u000F\\u000aA'\\u0042\\u0022\\u005c\\\\\\\"\\/\",\n"
                + "  \"literals\": [null, true, false]\n"
                + "}";

            const string expected = "{\"literals\":[null,true,false],"
                + "\"numbers\":[333333333.3333333,1e+30,4.5,0.002,1e-27],"
                + "\"string\":\"\u20ac$\\u000f\\nA'B\\\"\\\\\\\\\\\"/\"}";

            Assert.Equal(expected, JsonCanonicalizer.Canonicalize(input));
        }

        [Fact]
        public void Rfc8785_section_3_2_3_sorting_by_utf16_code_units()
        {
            const string input = "{\n"
                + "  \"\\u20ac\": \"Euro Sign\",\n"
                + "  \"\\r\": \"Carriage Return\",\n"
                + "  \"\\ufb33\": \"Hebrew Letter Dalet With Dagesh\",\n"
                + "  \"1\": \"One\",\n"
                + "  \"\\ud83d\\ude00\": \"Emoji: Grinning Face\",\n"
                + "  \"\\u0080\": \"Control\",\n"
                + "  \"\\u00f6\": \"Latin Small Letter O With Diaeresis\"\n"
                + "}";

            const string expected = "{"
                + "\"\\r\":\"Carriage Return\","
                + "\"1\":\"One\","
                + "\"\u0080\":\"Control\","
                + "\"\u00f6\":\"Latin Small Letter O With Diaeresis\","
                + "\"\u20ac\":\"Euro Sign\","
                + "\"\ud83d\ude00\":\"Emoji: Grinning Face\","
                + "\"\ufb33\":\"Hebrew Letter Dalet With Dagesh\""
                + "}";

            Assert.Equal(expected, JsonCanonicalizer.Canonicalize(input));
        }

        [Theory]
        [InlineData(0x0000000000000000UL, "0")]
        [InlineData(0x8000000000000000UL, "0")]
        [InlineData(0x0000000000000001UL, "5e-324")]
        [InlineData(0x8000000000000001UL, "-5e-324")]
        [InlineData(0x7fefffffffffffffUL, "1.7976931348623157e+308")]
        [InlineData(0xffefffffffffffffUL, "-1.7976931348623157e+308")]
        [InlineData(0x4340000000000000UL, "9007199254740992")]
        [InlineData(0xc340000000000000UL, "-9007199254740992")]
        [InlineData(0x4430000000000000UL, "295147905179352830000")]
        [InlineData(0x44b52d02c7e14af5UL, "9.999999999999997e+22")]
        [InlineData(0x44b52d02c7e14af6UL, "1e+23")]
        [InlineData(0x44b52d02c7e14af7UL, "1.0000000000000003e+23")]
        [InlineData(0x444b1ae4d6e2ef4eUL, "999999999999999700000")]
        [InlineData(0x444b1ae4d6e2ef4fUL, "999999999999999900000")]
        [InlineData(0x444b1ae4d6e2ef50UL, "1e+21")]
        [InlineData(0x3eb0c6f7a0b5ed8cUL, "9.999999999999997e-7")]
        [InlineData(0x3eb0c6f7a0b5ed8dUL, "0.000001")]
        [InlineData(0x41b3de4355555553UL, "333333333.3333332")]
        [InlineData(0x41b3de4355555554UL, "333333333.33333325")]
        [InlineData(0x41b3de4355555555UL, "333333333.3333333")]
        [InlineData(0x41b3de4355555556UL, "333333333.3333334")]
        [InlineData(0x41b3de4355555557UL, "333333333.33333343")]
        [InlineData(0xbecbf647612f3696UL, "-0.0000033333333333333333")]
        [InlineData(0x43143ff3c1cb0959UL, "1424953923781206.2")]
        public void Rfc8785_appendix_b_numbers(ulong bits, string expected)
        {
            double value = BitConverter.Int64BitsToDouble(unchecked((long)bits));
            Assert.Equal(expected, JsonCanonicalizer.SerializeNumber(value));

            // And through the parser: the shortest form must read back to itself.
            Assert.Equal(expected, JsonCanonicalizer.Canonicalize(expected));
        }

        [Theory]
        [InlineData(0x7fffffffffffffffUL)] // NaN
        [InlineData(0x7ff0000000000000UL)] // Infinity
        [InlineData(0xfff0000000000000UL)] // -Infinity
        public void Rfc8785_appendix_b_non_finite_numbers_are_refused(ulong bits)
        {
            double value = BitConverter.Int64BitsToDouble(unchecked((long)bits));
            Assert.Throws<FormatException>(() => JsonCanonicalizer.SerializeNumber(value));
        }

        [Theory]
        [InlineData("1", "1")]
        [InlineData("-0", "0")]
        [InlineData("1.0", "1")]
        [InlineData("100", "100")]
        [InlineData("1e2", "100")]
        [InlineData("0.1", "0.1")]
        [InlineData("1E-7", "1e-7")]
        [InlineData("123456789012345678901234", "1.2345678901234568e+23")]
        public void Numbers_take_their_shortest_ecmascript_form(string input, string expected)
        {
            Assert.Equal(expected, JsonCanonicalizer.Canonicalize(input));
        }

        [Fact]
        public void Nested_objects_are_sorted_and_whitespace_is_dropped()
        {
            Assert.Equal(
                "{\"a\":[{\"x\":1,\"y\":2}],\"b\":{\"c\":true,\"d\":null}}",
                JsonCanonicalizer.Canonicalize("{ \"b\": { \"d\": null, \"c\": true }, \"a\": [ { \"y\": 2, \"x\": 1 } ] }"));
        }

        [Fact]
        public void Control_characters_use_lowercase_unicode_escapes()
        {
            Assert.Equal("\"\\u0001\\b\\t\\n\\f\\r\\u001f\"", JsonCanonicalizer.Canonicalize("\"\\u0001\\b\\t\\n\\f\\r\\u001F\""));
        }

        [Theory]
        [InlineData("{\"a\":1,\"a\":2}")]
        [InlineData("{\"a\":1,\"\\u0061\":2}")]
        [InlineData("1e400")]
        [InlineData("-1e400")]
        [InlineData("[1,]")]
        [InlineData("{\"a\":1} // comment")]
        [InlineData("1 2")]
        [InlineData("")]
        [InlineData("\"\\ud800\"")]
        public void Inputs_with_no_canonical_form_are_refused(string input)
        {
            Assert.Throws<FormatException>(() => JsonCanonicalizer.Canonicalize(input));
        }
    }
}
