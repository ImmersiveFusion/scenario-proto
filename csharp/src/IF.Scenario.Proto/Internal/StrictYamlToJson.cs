// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace IF.Scenario.Proto.Internal
{
    /// <summary>
    /// Reads restricted YAML and writes the equivalent JSON, which the JSON rule then decodes.
    /// </summary>
    /// <remarks>
    /// <para>Refused: directives (<c>%YAML</c>, <c>%TAG</c>), anchors, aliases, merge keys (<c>&lt;&lt;</c>),
    /// duplicate keys, explicit tags, non-scalar keys, more than one document, and an empty stream.</para>
    /// <para>Plain (unquoted) scalars resolve by the YAML 1.2 core schema: null, booleans, integers (decimal,
    /// <c>0o</c> octal, <c>0x</c> hex) and floats (including <c>.inf</c> and <c>.nan</c>). Every other scalar,
    /// and every quoted or block scalar, is a string. Integers are written as exact JSON numbers; infinities
    /// and NaN are written as the ProtoJSON strings <c>"Infinity"</c>, <c>"-Infinity"</c> and <c>"NaN"</c>.</para>
    /// </remarks>
    internal static class StrictYamlToJson
    {
        private static readonly Regex DecimalInt = new Regex(@"^[-+]?[0-9]+$", RegexOptions.CultureInvariant);
        private static readonly Regex OctalInt = new Regex(@"^0o[0-7]+$", RegexOptions.CultureInvariant);
        private static readonly Regex HexInt = new Regex(@"^0x[0-9a-fA-F]+$", RegexOptions.CultureInvariant);
        private static readonly Regex Float = new Regex(
            @"^(?<sign>[-+]?)(?<int>[0-9]*)(?:\.(?<frac>[0-9]*))?(?:[eE](?<exp>[-+]?[0-9]+))?$",
            RegexOptions.CultureInvariant);
        private static readonly Regex Infinity = new Regex(@"^(?<sign>[-+]?)\.(?:inf|Inf|INF)$", RegexOptions.CultureInvariant);
        private static readonly Regex NotANumber = new Regex(@"^\.(?:nan|NaN|NAN)$", RegexOptions.CultureInvariant);

        public static byte[] Convert(string yaml, int maxDepth)
        {
            if (HasDirective(yaml))
            {
                throw new RefusalException(RefusalCode.YamlDirective, "YAML directives (%YAML, %TAG) are not allowed.");
            }

            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false, SkipValidation = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            {
                var parser = new Parser(new StringReader(yaml));
                var frames = new Stack<Frame>();
                int documents = 0;
                bool wroteRoot = false;

                try
                {
                    while (parser.MoveNext())
                    {
                        ParsingEvent current = parser.Current!;
                        switch (current)
                        {
                            case StreamStart _:
                            case StreamEnd _:
                            case DocumentEnd _:
                            case Comment _:
                                break;

                            case DocumentStart _:
                                documents++;
                                if (documents > 1)
                                {
                                    throw Refuse(RefusalCode.MalformedYaml, "YAML input holds more than one document.", current);
                                }

                                break;

                            case AnchorAlias _:
                                throw Refuse(RefusalCode.YamlAnchorOrAlias, "YAML aliases are not allowed.", current);

                            case Scalar scalar:
                                CheckNode(scalar);
                                if (IsExpectingKey(frames))
                                {
                                    WriteKey(writer, frames.Peek(), scalar);
                                }
                                else
                                {
                                    WriteScalarValue(writer, scalar);
                                    AfterValue(frames);
                                    wroteRoot |= frames.Count == 0;
                                }

                                break;

                            case MappingStart mapping:
                                CheckNode(mapping);
                                RefuseComplexKey(frames, current);
                                writer.WriteStartObject();
                                frames.Push(new Frame(isMapping: true));
                                CheckDepth(frames.Count, maxDepth, current);
                                break;

                            case MappingEnd _:
                                frames.Pop();
                                writer.WriteEndObject();
                                AfterValue(frames);
                                wroteRoot |= frames.Count == 0;
                                break;

                            case SequenceStart sequence:
                                CheckNode(sequence);
                                RefuseComplexKey(frames, current);
                                writer.WriteStartArray();
                                frames.Push(new Frame(isMapping: false));
                                CheckDepth(frames.Count, maxDepth, current);
                                break;

                            case SequenceEnd _:
                                frames.Pop();
                                writer.WriteEndArray();
                                AfterValue(frames);
                                wroteRoot |= frames.Count == 0;
                                break;

                            default:
                                throw Refuse(RefusalCode.MalformedYaml, "Unexpected YAML event " + current.GetType().Name + ".", current);
                        }
                    }
                }
                catch (YamlException ex)
                {
                    throw new RefusalException(RefusalCode.MalformedYaml, "YAML is not well formed: " + ex.Message);
                }
                catch (ArgumentException ex)
                {
                    // Utf8JsonWriter refuses strings that are not valid UTF-16, such as a lone surrogate from an escape.
                    throw new RefusalException(RefusalCode.MalformedYaml, "YAML scalar cannot be represented as JSON: " + ex.Message);
                }

                if (documents == 0 || !wroteRoot)
                {
                    throw new RefusalException(RefusalCode.MalformedYaml, "YAML input is empty.");
                }

                writer.Flush();
            }

            return stream.ToArray();
        }

        /// <summary>
        /// Whether the first line that is not blank and not a comment starts with '%'. Directives can only open a YAML
        /// stream and no node can start with '%', so that is the whole test. The Go reader uses the same one, with
        /// the line breaks YAML counts.
        /// </summary>
        internal static bool HasDirective(string yaml)
        {
            int start = 0;
            while (start <= yaml.Length)
            {
                int end = start;
                while (end < yaml.Length && !IsBreak(yaml[end]))
                {
                    end++;
                }

                string line = yaml.Substring(start, end - start);
                string trimmed = line.TrimStart(' ', '\t');
                if (trimmed.Length > 0 && trimmed[0] != '#')
                {
                    return line[0] == '%';
                }

                if (end >= yaml.Length)
                {
                    return false;
                }

                start = end + (yaml[end] == '\r' && end + 1 < yaml.Length && yaml[end + 1] == '\n' ? 2 : 1);
            }

            return false;
        }

        private static bool IsBreak(char c) => c == '\n' || c == '\r' || c == '\u0085' || c == '\u2028' || c == '\u2029';

        private static void CheckNode(NodeEvent node)
        {
            if (!node.Anchor.IsEmpty)
            {
                throw Refuse(RefusalCode.YamlAnchorOrAlias, "YAML anchors are not allowed (&" + node.Anchor.Value + ").", node);
            }

            if (!node.Tag.IsEmpty)
            {
                throw Refuse(RefusalCode.YamlTag, "YAML tags are not allowed (" + node.Tag + ").", node);
            }
        }

        private static bool IsExpectingKey(Stack<Frame> frames) =>
            frames.Count > 0 && frames.Peek().IsMapping && frames.Peek().ExpectingKey;

        private static void RefuseComplexKey(Stack<Frame> frames, ParsingEvent at)
        {
            if (IsExpectingKey(frames))
            {
                throw Refuse(RefusalCode.YamlComplexKey, "YAML mapping keys must be scalars.", at);
            }
        }

        private static void WriteKey(Utf8JsonWriter writer, Frame frame, Scalar scalar)
        {
            if (scalar.Style == ScalarStyle.Plain && scalar.Value == "<<")
            {
                throw Refuse(RefusalCode.YamlMergeKey, "YAML merge keys (<<) are not allowed.", scalar);
            }

            if (!frame.Keys.Add(scalar.Value))
            {
                throw Refuse(RefusalCode.YamlDuplicateKey, "Duplicate YAML key \"" + scalar.Value + "\".", scalar);
            }

            writer.WritePropertyName(scalar.Value);
            frame.ExpectingKey = false;
        }

        private static void AfterValue(Stack<Frame> frames)
        {
            if (frames.Count > 0 && frames.Peek().IsMapping)
            {
                frames.Peek().ExpectingKey = true;
            }
        }

        private static void WriteScalarValue(Utf8JsonWriter writer, Scalar scalar)
        {
            string value = scalar.Value;
            if (scalar.Style != ScalarStyle.Plain)
            {
                writer.WriteStringValue(value);
                return;
            }

            switch (value)
            {
                case "":
                case "~":
                case "null":
                case "Null":
                case "NULL":
                    writer.WriteNullValue();
                    return;
                case "true":
                case "True":
                case "TRUE":
                    writer.WriteBooleanValue(true);
                    return;
                case "false":
                case "False":
                case "FALSE":
                    writer.WriteBooleanValue(false);
                    return;
            }

            if (DecimalInt.IsMatch(value))
            {
                BigInteger number = BigInteger.Parse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                writer.WriteRawValue(number.ToString(CultureInfo.InvariantCulture), skipInputValidation: false);
                return;
            }

            if (OctalInt.IsMatch(value))
            {
                BigInteger number = BigInteger.Zero;
                for (int i = 2; i < value.Length; i++)
                {
                    number = (number * 8) + (value[i] - '0');
                }

                writer.WriteRawValue(number.ToString(CultureInfo.InvariantCulture), skipInputValidation: false);
                return;
            }

            if (HexInt.IsMatch(value))
            {
                // The leading "0" keeps BigInteger from reading a high first digit as a sign bit.
                BigInteger number = BigInteger.Parse("0" + value.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                writer.WriteRawValue(number.ToString(CultureInfo.InvariantCulture), skipInputValidation: false);
                return;
            }

            Match inf = Infinity.Match(value);
            if (inf.Success)
            {
                writer.WriteStringValue(inf.Groups["sign"].Value == "-" ? "-Infinity" : "Infinity");
                return;
            }

            if (NotANumber.IsMatch(value))
            {
                writer.WriteStringValue("NaN");
                return;
            }

            string? json = FloatToJsonNumber(value);
            if (json != null)
            {
                writer.WriteRawValue(json, skipInputValidation: false);
                return;
            }

            writer.WriteStringValue(value);
        }

        /// <summary>
        /// Rewrites a YAML 1.2 core-schema float as a JSON number with the same decimal value, or returns null
        /// when the text is not such a float. YAML allows <c>+1.5</c>, <c>.5</c>, <c>1.</c> and <c>007.5</c>; JSON does not.
        /// </summary>
        internal static string? FloatToJsonNumber(string value)
        {
            Match m = Float.Match(value);
            if (!m.Success)
            {
                return null;
            }

            string intPart = m.Groups["int"].Value;
            string frac = m.Groups["frac"].Success ? m.Groups["frac"].Value : string.Empty;
            bool hasDot = m.Groups["frac"].Success;

            // Core schema: either digits before the dot, or a dot followed by at least one digit.
            if (intPart.Length == 0 && (!hasDot || frac.Length == 0))
            {
                return null;
            }

            var sb = new StringBuilder();
            if (m.Groups["sign"].Value == "-")
            {
                sb.Append('-');
            }

            string trimmed = intPart.TrimStart('0');
            sb.Append(trimmed.Length == 0 ? "0" : trimmed);

            if (frac.Length > 0)
            {
                sb.Append('.').Append(frac);
            }

            if (m.Groups["exp"].Success)
            {
                sb.Append('e').Append(m.Groups["exp"].Value);
            }

            return sb.ToString();
        }

        private static void CheckDepth(int depth, int maxDepth, ParsingEvent at)
        {
            if (depth > maxDepth)
            {
                throw Refuse(RefusalCode.TooDeep, "YAML nesting exceeds " + maxDepth + ".", at);
            }
        }

        private static RefusalException Refuse(RefusalCode code, string reason, ParsingEvent at) =>
            new RefusalException(code, reason + " (line " + at.Start.Line + ", column " + at.Start.Column + ")");

        private sealed class Frame
        {
            public Frame(bool isMapping)
            {
                IsMapping = isMapping;
                ExpectingKey = isMapping;
            }

            public bool IsMapping { get; }

            public bool ExpectingKey { get; set; }

            public HashSet<string> Keys { get; } = new HashSet<string>(StringComparer.Ordinal);
        }
    }
}
