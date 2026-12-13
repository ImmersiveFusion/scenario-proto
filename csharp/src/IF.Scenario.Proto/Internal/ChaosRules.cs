// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Google.Protobuf;
using PayloadMessage = IF.Scenario.Proto.Payload.V1Development.Payload;

namespace IF.Scenario.Proto.Internal
{
    /// <summary>
    /// "No chaos" has one spelling (docs/specification.md): <c>chaos</c> absent, binary field 3 once with
    /// length 0, or JSON/YAML <c>"chaos": {}</c>. Every other spelling of an empty chaos is refused, so two
    /// readers never disagree on whether a payload carries chaos.
    /// </summary>
    /// <remarks>
    /// Google.Protobuf merges a repeated message field and reads JSON <c>null</c> as "not set", so neither a
    /// second field 3 nor <c>"chaos": null</c> can be seen after parsing. These checks run on the input.
    /// </remarks>
    internal static class ChaosRules
    {
        private const string ChaosJsonName = "chaos";

        /// <summary>
        /// Walks the top level of a binary payload. Refuses a second field 3, and a field 3 whose tag or length is
        /// not in its shortest varint form (an empty chaos is exactly the two bytes <c>1a 00</c>). Returns true when
        /// field 3 occurs once with a non-zero length, so the caller can refuse it if it decodes to an empty
        /// <c>Chaos</c>.
        /// </summary>
        /// <remarks>
        /// Run after <see cref="BinaryUnknownFieldScanner"/>, which has already refused malformed input, unknown
        /// fields and wrong wire types, so every top-level field here is 1, 2 or 3 with wire type 2.
        /// </remarks>
        public static bool CheckBinary(byte[] data)
        {
            int position = 0;
            int occurrences = 0;
            bool hasBytes = false;
            while (position < data.Length)
            {
                ulong tag = ReadVarint(data, ref position, out bool tagMinimal);
                int fieldNumber = (int)(tag >> 3);
                int wireType = (int)(tag & 7);
                if (wireType != 2)
                {
                    throw new RefusalException(RefusalCode.UnknownField, "Payload field " + fieldNumber + " must have wire type 2.");
                }

                ulong length = ReadVarint(data, ref position, out bool lengthMinimal);
                if (length > (ulong)(data.Length - position))
                {
                    throw new RefusalException(RefusalCode.MalformedBinary, "Payload field " + fieldNumber + " is truncated.");
                }

                position += (int)length;
                if (fieldNumber != PayloadMessage.ChaosFieldNumber)
                {
                    continue;
                }

                occurrences++;
                if (occurrences > 1)
                {
                    throw new RefusalException(RefusalCode.ChaosRepeated, "Payload field 3 (chaos) occurs more than once.");
                }

                if (!tagMinimal || !lengthMinimal)
                {
                    throw new RefusalException(
                        RefusalCode.ChaosNotMinimal,
                        "Payload field 3 (chaos) has a tag or length that is not in its shortest form; an empty chaos is exactly 1a 00.");
                }

                hasBytes = length > 0;
            }

            return hasBytes;
        }

        /// <summary>Reads a varint. It is minimal when it is one byte, or its last byte is not zero.</summary>
        private static ulong ReadVarint(byte[] data, ref int position, out bool minimal)
        {
            ulong value = 0;
            int start = position;
            for (int shift = 0; shift < 64; shift += 7)
            {
                if (position >= data.Length)
                {
                    throw new RefusalException(RefusalCode.MalformedBinary, "Truncated varint at byte " + start + ".");
                }

                byte b = data[position++];
                value |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                {
                    minimal = position - start == 1 || b != 0;
                    return value;
                }
            }

            throw new RefusalException(RefusalCode.MalformedBinary, "Varint longer than 10 bytes at byte " + start + ".");
        }

        /// <summary>
        /// Checks the top-level <c>chaos</c> member of a JSON payload. Refuses <c>null</c> and any value that is
        /// not an object. Returns true when it is an object with at least one member, so the caller can refuse it
        /// if it decodes to an empty <c>Chaos</c>.
        /// </summary>
        public static bool CheckJson(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(ChaosJsonName, out JsonElement chaos))
            {
                return false;
            }

            switch (chaos.ValueKind)
            {
                case JsonValueKind.Null:
                    throw new RefusalException(
                        RefusalCode.EmptyChaosSpelling,
                        "\"chaos\" is null. An empty chaos is spelled only as absent or {}.");
                case JsonValueKind.Object:
                    foreach (JsonProperty unused in chaos.EnumerateObject())
                    {
                        return true;
                    }

                    return false;

                default:
                    throw new RefusalException(RefusalCode.MalformedJson, "\"chaos\" is not a JSON object.");
            }
        }

        /// <summary>
        /// Refuses a chaos that the input spelled with content (JSON members, or binary bytes) but that decodes to
        /// an empty message, such as <c>{"faults": []}</c>, <c>{"name": ""}</c> or a field 3 holding only
        /// default values. A field with presence, such as <c>{"graph": {}}</c>, makes the message non-empty.
        /// </summary>
        public static void RefuseIfDecodedEmpty(IMessage? chaos, string spelling)
        {
            if (chaos != null && chaos.CalculateSize() == 0)
            {
                throw new RefusalException(
                    RefusalCode.EmptyChaosSpelling,
                    "The chaos " + spelling + " decodes to an empty chaos. An empty chaos is spelled only as absent, {} or binary field 3 with length 0.");
            }
        }
    }
}
