// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Text;
using System.Text.Json;
using Google.Protobuf;
using IF.Scenario.Proto.Internal;
using PayloadMessage = IF.Scenario.Proto.Payload.V1Development.Payload;

namespace IF.Scenario.Proto
{
    /// <summary>
    /// The C# reference decoder for a full <c>Payload</c>: the baseline, its traffic and its chaos.
    /// </summary>
    /// <remarks>
    /// <para>This decoder accepts valid chaos. The Go reference decoder that a real-traffic producer calls reads
    /// the baseline only and refuses any chaos; each conformance vector states the expected result for both.</para>
    /// <para>The rules (docs/specification.md):</para>
    /// <list type="bullet">
    /// <item><description>Binary: any field the schema does not define, at any depth, is a refusal. Field 3
    /// (chaos) occurs at most once, and a field 3 with bytes that decode to an empty chaos is refused.</description></item>
    /// <item><description>JSON: one well-formed value, no duplicate keys, no field set twice through its two
    /// names, at most one member per oneof, then strict ProtoJSON where an unknown field is an error.
    /// <c>"chaos": null</c>, a <c>chaos</c> that is not an object, and a <c>chaos</c> object with members
    /// that decodes to an empty chaos (<c>{"faults": []}</c>, <c>{"name": ""}</c>) are refused.</description></item>
    /// <item><description>YAML: UTF-8 with no byte order mark, one document, no anchors, aliases, merge keys,
    /// duplicate keys or explicit tags, plain scalars by the YAML 1.2 core schema; it is converted to JSON and
    /// the JSON rule applies to those bytes.</description></item>
    /// <item><description>Every format: at most <see cref="MaxInputBytes"/> bytes and <see cref="MaxDepth"/> message
    /// levels; strings valid UTF-8; enum values the schema defines, with <c>Operation.kind</c> SERVER, CONSUMER or
    /// INTERNAL; <c>requests_per_second</c> finite and not negative; Durations not negative, in range and
    /// normalized; no <c>key_strindex</c> or <c>string_value_strindex</c>; no empty attribute key. JSON and YAML:
    /// a 64-bit integer as a number at most 2^53, one Duration spelling, standard padded base64. Binary: field 3
    /// in its shortest form.</description></item>
    /// <item><description>Every format: the baseline graph must be present, and no baseline attribute may use
    /// <c>http.response.status_code</c>, <c>rpc.grpc.status_code</c>, <c>error.type</c>, <c>exception.*</c>,
    /// or the span status keys <c>otel.status_code</c> and <c>otel.status_description</c>.</description></item>
    /// </list>
    /// <para>A refusal is returned as a <see cref="PayloadDecodeResult"/>, never thrown. An unexpected internal
    /// failure is also returned as a refusal (<see cref="RefusalCode.InternalError"/>): the decoder fails closed.</para>
    /// </remarks>
    public static class PayloadDecoder
    {
        /// <summary>The deepest message nesting the decoder accepts, in every format; the payload is level 1
        /// (docs/specification.md, "Limits for readers").</summary>
        public const int MaxDepth = 64;

        /// <summary>The deepest JSON or YAML container nesting the decoder reads, and the canonicalizer's limit. A
        /// message level is at most an object and an array, so any payload within <see cref="MaxDepth"/> fits.</summary>
        public const int MaxTextNesting = 2 * MaxDepth;

        /// <summary>The largest input the decoder reads, in bytes, in every format: 1 MiB.</summary>
        public const int MaxInputBytes = 1 << 20;

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        private static readonly JsonParser StrictJsonParser = new JsonParser(
            JsonParser.Settings.Default.WithIgnoreUnknownFields(false).WithRecursionLimit(MaxTextNesting));

        /// <summary>Decodes a full <c>Payload</c> under the strict rules.</summary>
        /// <param name="bytes">The serialized payload. JSON and YAML must be UTF-8; binary vectors are raw bytes, not hex.</param>
        /// <param name="format">How <paramref name="bytes"/> is encoded.</param>
        /// <returns>The accepted payload, or a refusal with its code and reason. Never throws for a refusal.</returns>
        public static PayloadDecodeResult DecodeStrict(ReadOnlySpan<byte> bytes, PayloadFormat format)
        {
            try
            {
                if (bytes.Length > MaxInputBytes && Enum.IsDefined(typeof(PayloadFormat), format))
                {
                    return PayloadDecodeResult.Refuse(
                        RefusalCode.InputTooLarge, "The input is " + bytes.Length + " bytes; the limit is " + MaxInputBytes + ".");
                }

                PayloadMessage payload;
                switch (format)
                {
                    case PayloadFormat.Binary:
                        payload = DecodeBinary(bytes);
                        break;
                    case PayloadFormat.Json:
                        payload = DecodeJson(bytes);
                        break;
                    case PayloadFormat.Yaml:
                        payload = DecodeYaml(bytes);
                        break;
                    default:
                        return PayloadDecodeResult.Refuse(RefusalCode.UnsupportedFormat, "Unsupported payload format " + (int)format + ".");
                }

                BaselineRules.Check(payload.Baseline);
                ValueRules.Check(payload, MaxDepth);
                return PayloadDecodeResult.Accept(payload);
            }
            catch (RefusalException ex)
            {
                return PayloadDecodeResult.Refuse(ex.Code, ex.Message);
            }
            catch (Exception ex)
            {
                return PayloadDecodeResult.Refuse(RefusalCode.InternalError, "Unexpected decoder failure: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static PayloadMessage DecodeBinary(ReadOnlySpan<byte> bytes)
        {
            byte[] data = bytes.ToArray();
            PayloadMessage payload;
            bool chaosHasBytes;
            try
            {
                BinaryUnknownFieldScanner.Scan(data, PayloadMessage.Descriptor, MaxDepth);
                chaosHasBytes = ChaosRules.CheckBinary(data);
                payload = PayloadMessage.Parser.ParseFrom(data);
            }
            catch (InvalidProtocolBufferException ex)
            {
                throw new RefusalException(RefusalCode.MalformedBinary, "Binary payload is not well formed: " + ex.Message);
            }

            if (chaosHasBytes)
            {
                ChaosRules.RefuseIfDecodedEmpty(payload.Chaos, "in binary field 3");
            }

            return payload;
        }

        private static PayloadMessage DecodeJson(ReadOnlySpan<byte> utf8)
        {
            string text = ToStrictString(utf8, "JSON");

            JsonDuplicateKeyCheck.Check(utf8, MaxTextNesting);

            var documentOptions = new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = MaxTextNesting + 1,
            };

            bool chaosHasMembers;
            try
            {
                using (JsonDocument document = JsonDocument.Parse(utf8.ToArray(), documentOptions))
                {
                    ProtoJsonFieldCheck.Check(document.RootElement, PayloadMessage.Descriptor);
                    chaosHasMembers = ChaosRules.CheckJson(document.RootElement);
                }
            }
            catch (JsonException ex)
            {
                throw new RefusalException(RefusalCode.MalformedJson, "JSON is not well formed: " + ex.Message);
            }

            PayloadMessage payload;
            try
            {
                payload = StrictJsonParser.Parse<PayloadMessage>(text);
            }
            catch (InvalidProtocolBufferException ex)
            {
                throw new RefusalException(RefusalCode.MalformedJson, "Not a valid ProtoJSON Payload: " + ex.Message);
            }
            catch (InvalidJsonException ex)
            {
                throw new RefusalException(RefusalCode.MalformedJson, "JSON is not well formed: " + ex.Message);
            }
            catch (FormatException ex)
            {
                throw new RefusalException(RefusalCode.MalformedJson, "Not a valid ProtoJSON Payload: " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                throw new RefusalException(RefusalCode.MalformedJson, "Not a valid ProtoJSON Payload: " + ex.Message);
            }

            if (chaosHasMembers)
            {
                ChaosRules.RefuseIfDecodedEmpty(payload.Chaos, "object");
            }

            return payload;
        }

        private static PayloadMessage DecodeYaml(ReadOnlySpan<byte> utf8)
        {
            string text = ToStrictString(utf8, "YAML");
            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                throw new RefusalException(RefusalCode.MalformedYaml, "YAML input starts with a byte order mark.");
            }

            int breakLike = text.IndexOfAny(new[] { '\u0085', '\u2028', '\u2029' });
            if (breakLike >= 0)
            {
                // YAML 1.1 reads these as line breaks and YAML 1.2 does not, so YAML libraries disagree on them.
                throw new RefusalException(RefusalCode.MalformedYaml, "YAML input holds U+0085, U+2028 or U+2029 at character " + breakLike + ".");
            }

            byte[] json = StrictYamlToJson.Convert(text, MaxTextNesting);
            return DecodeJson(json);
        }

        private static string ToStrictString(ReadOnlySpan<byte> utf8, string what)
        {
            try
            {
                return StrictUtf8.GetString(utf8.ToArray());
            }
            catch (DecoderFallbackException ex)
            {
                throw new RefusalException(RefusalCode.InvalidUtf8, what + " input is not valid UTF-8: " + ex.Message);
            }
        }
    }
}
