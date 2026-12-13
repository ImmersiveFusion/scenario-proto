// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections;
using Google.Protobuf;
using Google.Protobuf.Reflection;

namespace IF.Scenario.Proto.Internal
{
    /// <summary>
    /// The value rules and the depth limit, checked on the decoded payload in every format
    /// (docs/specification.md, "Values" and "Limits for readers").
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><description>Message nesting is at most <see cref="PayloadDecoder.MaxDepth"/> levels, the payload being level 1.</description></item>
    /// <item><description>Every enum value is one the schema defines, and <c>Operation.kind</c> is
    /// <c>SPAN_KIND_INTERNAL</c>, <c>SPAN_KIND_SERVER</c> or <c>SPAN_KIND_CONSUMER</c>.</description></item>
    /// <item><description><c>Traffic.requests_per_second</c> is finite and not negative.</description></item>
    /// <item><description>Every <c>google.protobuf.Duration</c> has seconds in 0..315576000000 and nanos in
    /// 0..999999999: not negative, in range and normalized.</description></item>
    /// <item><description>No <c>KeyValue</c> sets <c>key_strindex</c> and no <c>AnyValue</c> sets
    /// <c>string_value_strindex</c>.</description></item>
    /// </list>
    /// The Go baseline reader checks the same rules on the baseline half; this reader checks the whole payload.
    /// </remarks>
    internal static class ValueRules
    {
        public const long MaxDurationSeconds = 315576000000L;

        private const string DurationName = "google.protobuf.Duration";
        private const string OperationName = "immersivefusion.proto.baseline.v1development.Operation";
        private const string RequestsPerSecondName = "immersivefusion.proto.baseline.v1development.Traffic.requests_per_second";
        private const string KeyStrindexName = "opentelemetry.proto.common.v1.KeyValue.key_strindex";
        private const string StringValueStrindexName = "opentelemetry.proto.common.v1.AnyValue.string_value_strindex";

        public static void Check(IMessage message, int maxDepth)
        {
            Walk(message, message.Descriptor.Name, 1, maxDepth);
        }

        private static void Walk(IMessage message, string path, int depth, int maxDepth)
        {
            if (depth > maxDepth)
            {
                throw new RefusalException(RefusalCode.TooDeep, "Message nesting is deeper than " + maxDepth + " levels at " + path + ".");
            }

            MessageDescriptor descriptor = message.Descriptor;
            if (descriptor.FullName == DurationName)
            {
                long seconds = (long)descriptor.FindFieldByNumber(1).Accessor.GetValue(message);
                int nanos = (int)descriptor.FindFieldByNumber(2).Accessor.GetValue(message);
                if (seconds < 0 || seconds > MaxDurationSeconds || nanos < 0 || nanos > 999999999)
                {
                    throw Invalid("Duration " + seconds + "s " + nanos + "ns at " + path + " is negative, out of range or not normalized.");
                }

                return;
            }

            foreach (FieldDescriptor field in descriptor.Fields.InFieldNumberOrder())
            {
                string fieldPath = path + "." + field.Name;

                if (field.IsMap)
                {
                    FieldDescriptor valueField = field.MessageType.FindFieldByNumber(2);
                    foreach (DictionaryEntry entry in (IDictionary)field.Accessor.GetValue(message))
                    {
                        Value(valueField, entry.Value, fieldPath + "[" + entry.Key + "]", depth, maxDepth);
                    }

                    continue;
                }

                if (field.IsRepeated)
                {
                    int index = 0;
                    foreach (object? item in (IList)field.Accessor.GetValue(message))
                    {
                        Value(field, item, fieldPath + "[" + index + "]", depth, maxDepth);
                        index++;
                    }

                    continue;
                }

                if (field.RealContainingOneof != null && !field.Accessor.HasValue(message))
                {
                    continue;
                }

                if (field.FullName == StringValueStrindexName)
                {
                    throw Invalid("string_value_strindex is set at " + fieldPath + ".");
                }

                if (descriptor.FullName == OperationName && field.Name == "kind")
                {
                    int kind = Convert.ToInt32(field.Accessor.GetValue(message));
                    if (kind != 1 && kind != 2 && kind != 5)
                    {
                        throw Invalid("Operation.kind " + kind + " at " + fieldPath + "; want SPAN_KIND_SERVER, SPAN_KIND_CONSUMER or SPAN_KIND_INTERNAL.");
                    }
                }

                Value(field, field.Accessor.GetValue(message), fieldPath, depth, maxDepth);
            }
        }

        private static void Value(FieldDescriptor field, object? value, string path, int depth, int maxDepth)
        {
            if (value == null)
            {
                return;
            }

            if (field.FullName == KeyStrindexName && Convert.ToInt32(value) != 0)
            {
                throw Invalid("key_strindex is set at " + path + ".");
            }

            if (field.FullName == RequestsPerSecondName)
            {
                double rps = (double)value;
                if (double.IsNaN(rps) || double.IsInfinity(rps) || rps < 0)
                {
                    throw Invalid("requests_per_second at " + path + " must be a finite number, not negative.");
                }
            }

            switch (field.FieldType)
            {
                case FieldType.Enum:
                    int number = Convert.ToInt32(value);
                    if (field.EnumType.FindValueByNumber(number) == null)
                    {
                        throw Invalid(number + " is not a " + field.EnumType.FullName + " value at " + path + ".");
                    }

                    break;
                case FieldType.Message:
                case FieldType.Group:
                    Walk((IMessage)value, path, depth + 1, maxDepth);
                    break;
            }
        }

        private static RefusalException Invalid(string reason) => new RefusalException(RefusalCode.InvalidValue, reason);
    }
}
