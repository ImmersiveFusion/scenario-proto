// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using IF.Scenario.Proto.Internal;
using Xunit;

namespace IF.Scenario.Proto.Tests
{
    /// <summary>The JSON duplicate-key pre-pass, on its own.</summary>
    public class JsonDuplicateKeyCheckTests
    {
        private const int Depth = 100;

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"a\":1,\"b\":{\"a\":1}}")]
        [InlineData("{\"a\":{\"x\":1},\"b\":{\"x\":1}}")]
        [InlineData("[{\"a\":1},{\"a\":2}]")]
        [InlineData("{\"a\":[{\"k\":1},{\"k\":2}],\"b\":[]}")]
        [InlineData("{\"A\":1,\"a\":2}")]
        [InlineData("\"just a string\"")]
        public void Accepts_json_without_duplicate_keys(string json)
        {
            JsonDuplicateKeyCheck.Check(Encoding.UTF8.GetBytes(json), Depth);
        }

        [Theory]
        [InlineData("{\"a\":1,\"a\":1}")]
        [InlineData("{\"a\":1,\"b\":2,\"a\":3}")]
        [InlineData("{\"outer\":{\"x\":1,\"x\":2}}")]
        [InlineData("[{\"ok\":1},{\"k\":1,\"k\":2}]")]
        [InlineData("{\"a\":1,\"\\u0061\":2}")]
        [InlineData("{\"chaos\":{},\"chaos\":null}")]
        public void Refuses_a_duplicate_key_at_any_depth(string json)
        {
            var ex = Assert.Throws<RefusalException>(() => JsonDuplicateKeyCheck.Check(Encoding.UTF8.GetBytes(json), Depth));
            Assert.Equal(RefusalCode.DuplicateKey, ex.Code);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("{\"a\":1,}")]
        [InlineData("[1,]")]
        [InlineData("{\"a\":1} /* c */")]
        [InlineData("// c\n{}")]
        [InlineData("{} {}")]
        [InlineData("{\"a\":1")]
        [InlineData("{'a':1}")]
        public void Refuses_malformed_json(string json)
        {
            var ex = Assert.Throws<RefusalException>(() => JsonDuplicateKeyCheck.Check(Encoding.UTF8.GetBytes(json), Depth));
            Assert.Equal(RefusalCode.MalformedJson, ex.Code);
        }

        [Fact]
        public void Refuses_a_byte_order_mark()
        {
            byte[] bytes = { 0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}' };
            var ex = Assert.Throws<RefusalException>(() => JsonDuplicateKeyCheck.Check(bytes, Depth));
            Assert.Equal(RefusalCode.MalformedJson, ex.Code);
        }

        [Fact]
        public void Refuses_nesting_past_the_limit()
        {
            string ok = new string('[', 3) + new string(']', 3);
            JsonDuplicateKeyCheck.Check(Encoding.UTF8.GetBytes(ok), 3);

            string deep = new string('[', 4) + new string(']', 4);
            var ex = Assert.Throws<RefusalException>(() => JsonDuplicateKeyCheck.Check(Encoding.UTF8.GetBytes(deep), 3));
            Assert.Equal(RefusalCode.TooDeep, ex.Code);
        }
    }
}
