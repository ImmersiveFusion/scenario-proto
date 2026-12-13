// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using Google.Protobuf;
using Google.Protobuf.Reflection;

namespace IF.Scenario.Proto.Internal
{
    /// <summary>
    /// Walks protobuf binary against the schema and refuses any field the schema does not define, at any depth.
    /// </summary>
    /// <remarks>
    /// Google.Protobuf keeps unknown fields in a private set with no public accessor, so the decoder cannot ask a
    /// parsed message whether it saw one. This walks the wire format instead, using the message descriptors. A
    /// known field number arriving with a wire type the field cannot use is refused too: the generated parser
    /// would file it as an unknown field. Packed and unpacked encodings of repeated scalars are both accepted,
    /// as protobuf parsers must accept both. Every string field must be valid UTF-8: Google.Protobuf would
    /// replace a bad byte with U+FFFD and read on, where Go refuses. The payload is nesting level 1.
    /// </remarks>
    internal static class BinaryUnknownFieldScanner
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        public static void Scan(byte[] bytes, MessageDescriptor descriptor, int maxDepth)
        {
            Scan(new CodedInputStream(bytes), descriptor, descriptor.Name, 1, maxDepth);
        }

        private static void Scan(CodedInputStream input, MessageDescriptor descriptor, string path, int depth, int maxDepth)
        {
            if (depth > maxDepth)
            {
                throw new RefusalException(RefusalCode.TooDeep, "Message nesting exceeds " + maxDepth + " at " + path + ".");
            }

            uint tag;
            while ((tag = input.ReadTag()) != 0)
            {
                int number = WireFormat.GetTagFieldNumber(tag);
                WireFormat.WireType wireType = WireFormat.GetTagWireType(tag);
                FieldDescriptor? field = descriptor.FindFieldByNumber(number);

                if (field == null)
                {
                    throw new RefusalException(
                        RefusalCode.UnknownField,
                        "Unknown field number " + number + " (wire type " + (int)wireType + ") in " + path + ".");
                }

                string fieldPath = path + "." + field.Name;

                if (field.FieldType == FieldType.Group)
                {
                    throw new RefusalException(RefusalCode.UnknownField, "Group fields are not part of this schema: " + fieldPath + ".");
                }

                WireFormat.WireType expected = ExpectedWireType(field.FieldType);
                bool packedForm = field.IsRepeated
                    && expected != WireFormat.WireType.LengthDelimited
                    && wireType == WireFormat.WireType.LengthDelimited;

                if (wireType != expected && !packedForm)
                {
                    throw new RefusalException(
                        RefusalCode.UnknownField,
                        "Field " + fieldPath + " (number " + number + ") arrived with wire type " + (int)wireType
                        + ", which the schema does not allow; it would be kept as an unknown field.");
                }

                if (field.FieldType == FieldType.Message)
                {
                    ByteString nested = input.ReadBytes();
                    Scan(new CodedInputStream(nested.ToByteArray()), field.MessageType, fieldPath, depth + 1, maxDepth);
                }
                else if (field.FieldType == FieldType.String)
                {
                    byte[] text = input.ReadBytes().ToByteArray();
                    try
                    {
                        StrictUtf8.GetString(text);
                    }
                    catch (DecoderFallbackException)
                    {
                        throw new RefusalException(RefusalCode.InvalidUtf8, "String field " + fieldPath + " is not valid UTF-8.");
                    }
                }
                else
                {
                    input.SkipLastField();
                }
            }
        }

        private static WireFormat.WireType ExpectedWireType(FieldType type)
        {
            switch (type)
            {
                case FieldType.Double:
                case FieldType.Fixed64:
                case FieldType.SFixed64:
                    return WireFormat.WireType.Fixed64;
                case FieldType.Float:
                case FieldType.Fixed32:
                case FieldType.SFixed32:
                    return WireFormat.WireType.Fixed32;
                case FieldType.String:
                case FieldType.Bytes:
                case FieldType.Message:
                    return WireFormat.WireType.LengthDelimited;
                case FieldType.Group:
                    return WireFormat.WireType.StartGroup;
                default:
                    // Int32, Int64, UInt32, UInt64, SInt32, SInt64, Bool, Enum.
                    return WireFormat.WireType.Varint;
            }
        }
    }
}
