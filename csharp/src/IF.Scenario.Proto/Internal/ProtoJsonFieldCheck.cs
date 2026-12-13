// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using Google.Protobuf.Reflection;

namespace IF.Scenario.Proto.Internal
{
    /// <summary>
    /// The schema-aware half of the JSON pre-pass. ProtoJSON accepts a field under its proto name
    /// (<c>service_id</c>) or its JSON name (<c>serviceId</c>), so an object can set one field twice without
    /// repeating a key. This walk refuses that, refuses a second member of a oneof, and refuses unknown keys
    /// with their path, at any depth. Well-known types keep their own JSON forms and are not descended into.
    /// <para>It also refuses the value spellings that Go and C# ProtoJSON read differently
    /// (docs/specification.md, "JSON"): a 64-bit integer written as a JSON number above 2^53 (C# reads it
    /// through a double), a Duration string outside <see cref="DurationPattern"/>, and bytes that are not
    /// standard padded base64.</para>
    /// </summary>
    internal static class ProtoJsonFieldCheck
    {
        // The patterns of docs/specification.md. They end in \z, not $: in .NET, $ also matches before a final
        // newline, so "1s\n" would pass.

        /// <summary>The one spelling of a Duration string.</summary>
        public const string DurationPattern = @"^-?(0|[1-9][0-9]{0,11})(\.[0-9]{1,9})?s\z";

        /// <summary>Standard, padded base64 (RFC 4648 section 4).</summary>
        public const string Base64Pattern = @"^(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/]{2}==|[A-Za-z0-9+/]{3}=)?\z";

        private const string MaxExactInteger = "9007199254740992";

        private static readonly Regex DurationRegex = new Regex(DurationPattern, RegexOptions.CultureInvariant);
        private static readonly Regex Base64Regex = new Regex(Base64Pattern, RegexOptions.CultureInvariant);
        private static readonly Regex NumberRegex = new Regex(@"^-?(?<int>[0-9]+)(?:\.(?<frac>[0-9]+))?(?:[eE](?<exp>[-+]?[0-9]+))?\z", RegexOptions.CultureInvariant);

        public static void Check(JsonElement root, MessageDescriptor descriptor)
        {
            Walk(root, descriptor, descriptor.Name);
        }

        private static void Walk(JsonElement element, MessageDescriptor descriptor, string path)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                // Not an object where a message is expected: the ProtoJSON parser reports it.
                return;
            }

            var seenFields = new Dictionary<int, string>();
            var seenOneofs = new Dictionary<string, string>(System.StringComparer.Ordinal);

            foreach (JsonProperty property in element.EnumerateObject())
            {
                FieldDescriptor? field = Find(descriptor, property.Name);
                if (field == null)
                {
                    throw new RefusalException(
                        RefusalCode.UnknownField,
                        "Unknown field \"" + property.Name + "\" in " + path + ".");
                }

                string fieldPath = path + "." + field.Name;

                if (seenFields.TryGetValue(field.FieldNumber, out string? earlier))
                {
                    throw new RefusalException(
                        RefusalCode.DuplicateField,
                        "Field " + fieldPath + " is set twice, as \"" + earlier + "\" and \"" + property.Name + "\".");
                }

                seenFields.Add(field.FieldNumber, property.Name);

                OneofDescriptor? oneof = field.RealContainingOneof;
                if (oneof != null)
                {
                    if (seenOneofs.TryGetValue(oneof.Name, out string? other))
                    {
                        throw new RefusalException(
                            RefusalCode.MultipleOneofMembers,
                            "Oneof " + path + "." + oneof.Name + " has more than one member set: \"" + other + "\" and \"" + property.Name + "\".");
                    }

                    seenOneofs.Add(oneof.Name, property.Name);
                }

                JsonElement value = property.Value;
                if (field.IsMap)
                {
                    if (value.ValueKind == JsonValueKind.Object)
                    {
                        FieldDescriptor valueField = field.MessageType.FindFieldByNumber(2);
                        foreach (JsonProperty entry in value.EnumerateObject())
                        {
                            CheckValue(valueField, entry.Value, fieldPath + "[" + entry.Name + "]");
                        }
                    }
                }
                else if (field.IsRepeated && value.ValueKind == JsonValueKind.Array)
                {
                    int index = 0;
                    foreach (JsonElement item in value.EnumerateArray())
                    {
                        CheckValue(field, item, fieldPath + "[" + index + "]");
                        index++;
                    }
                }
                else
                {
                    CheckValue(field, value, fieldPath);
                }
            }
        }

        private static void CheckValue(FieldDescriptor field, JsonElement value, string path)
        {
            switch (field.FieldType)
            {
                case FieldType.Message:
                    if (field.MessageType.FullName == "google.protobuf.Duration")
                    {
                        if (value.ValueKind == JsonValueKind.String && !DurationRegex.IsMatch(value.GetString()!))
                        {
                            throw new RefusalException(
                                RefusalCode.InvalidValue,
                                "Duration \"" + value.GetString() + "\" at " + path + " is not in the one spelling " + DurationPattern + ".");
                        }
                    }
                    else if (!IsWellKnown(field.MessageType))
                    {
                        Walk(value, field.MessageType, path);
                    }

                    break;
                case FieldType.Int32:
                case FieldType.UInt32:
                case FieldType.SInt32:
                case FieldType.Fixed32:
                case FieldType.SFixed32:
                    RequireWholeNumber(value, path);
                    break;
                case FieldType.Int64:
                case FieldType.UInt64:
                case FieldType.SInt64:
                case FieldType.Fixed64:
                case FieldType.SFixed64:
                    RequireWholeNumber(value, path);
                    if (value.ValueKind == JsonValueKind.Number && !IsExactInteger(value.GetRawText()))
                    {
                        throw new RefusalException(
                            RefusalCode.InvalidValue,
                            "64-bit integer " + value.GetRawText() + " at " + path + " is a JSON number above 2^53; write it as a string.");
                    }

                    break;
                case FieldType.Bytes:
                    if (value.ValueKind == JsonValueKind.String && !Base64Regex.IsMatch(value.GetString()!))
                    {
                        throw new RefusalException(RefusalCode.InvalidValue, "Bytes at " + path + " are not standard padded base64.");
                    }

                    break;
            }
        }

        private static void RequireWholeNumber(JsonElement value, string path)
        {
            if (value.ValueKind == JsonValueKind.Number && !IsWholeNumber(value.GetRawText()))
            {
                // Google.Protobuf reads the number through a double, so 1e-400 would underflow to an accepted 0.
                throw new RefusalException(
                    RefusalCode.InvalidValue,
                    "Integer " + value.GetRawText() + " at " + path + " is not a whole number.");
            }
        }

        /// <summary>
        /// Whether a JSON number is a whole number once its exponent is applied, decided from its text: with the
        /// leading and trailing zeros of its significant digits removed, the exponent left must not be negative.
        /// Zero is whole; an exponent too long to read is whole only when positive. The Go reader uses the same
        /// procedure.
        /// </summary>
        internal static bool IsWholeNumber(string number)
        {
            Match m = NumberRegex.Match(number);
            if (!m.Success)
            {
                return false;
            }

            string frac = m.Groups["frac"].Success ? m.Groups["frac"].Value : string.Empty;
            string digits = (m.Groups["int"].Value + frac).TrimStart('0');
            if (digits.Length == 0)
            {
                return true;
            }

            int trailingZeros = digits.Length - digits.TrimEnd('0').Length;
            string expText = m.Groups["exp"].Success ? m.Groups["exp"].Value.TrimStart('+') : "0";
            bool negativeExp = expText.StartsWith("-", System.StringComparison.Ordinal);
            string expDigits = expText.TrimStart('-').TrimStart('0');
            if (expDigits.Length > 9)
            {
                return !negativeExp;
            }

            long exp = expDigits.Length == 0 ? 0 : long.Parse(expDigits, System.Globalization.CultureInfo.InvariantCulture);
            return (negativeExp ? -exp : exp) - frac.Length + trailingZeros >= 0;
        }

        /// <summary>
        /// Whether a JSON number's magnitude is at most 2^53, decided exactly from its text: the number of integer
        /// digits settles it, except at 16, where the first 16 significant digits are compared with 2^53 and any
        /// further non-zero digit counts. The Go reference decoder uses the same procedure.
        /// </summary>
        internal static bool IsExactInteger(string number)
        {
            Match m = NumberRegex.Match(number);
            if (!m.Success)
            {
                return false;
            }

            string frac = m.Groups["frac"].Success ? m.Groups["frac"].Value : string.Empty;
            string digits = (m.Groups["int"].Value + frac).TrimStart('0');
            if (digits.Length == 0)
            {
                return true;
            }

            string expText = m.Groups["exp"].Success ? m.Groups["exp"].Value.TrimStart('+') : "0";
            bool negativeExp = expText.StartsWith("-", System.StringComparison.Ordinal);
            string expDigits = expText.TrimStart('-').TrimStart('0');
            if (expDigits.Length > 9)
            {
                return negativeExp;
            }

            long exp = expDigits.Length == 0 ? 0 : long.Parse(expDigits, System.Globalization.CultureInfo.InvariantCulture);
            long integerDigits = digits.Length + (negativeExp ? -exp : exp) - frac.Length;
            if (integerDigits != MaxExactInteger.Length)
            {
                return integerDigits < MaxExactInteger.Length;
            }

            string head = digits.Length >= MaxExactInteger.Length
                ? digits.Substring(0, MaxExactInteger.Length)
                : digits + new string('0', MaxExactInteger.Length - digits.Length);
            int order = string.CompareOrdinal(head, MaxExactInteger);
            if (order != 0)
            {
                return order < 0;
            }

            return digits.Length <= MaxExactInteger.Length || digits.Substring(MaxExactInteger.Length).TrimEnd('0').Length == 0;
        }

        private static FieldDescriptor? Find(MessageDescriptor descriptor, string name)
        {
            foreach (FieldDescriptor field in descriptor.Fields.InDeclarationOrder())
            {
                if (field.Name == name || field.JsonName == name)
                {
                    return field;
                }
            }

            return null;
        }

        private static bool IsWellKnown(MessageDescriptor descriptor) =>
            descriptor.File.Package == "google.protobuf";
    }
}
