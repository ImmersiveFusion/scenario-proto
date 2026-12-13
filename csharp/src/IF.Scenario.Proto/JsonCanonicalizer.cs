// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using IF.Scenario.Proto.Internal;

namespace IF.Scenario.Proto
{
    /// <summary>
    /// RFC 8785 JSON Canonicalization Scheme (JCS): object members sorted by the UTF-16 code units of their names,
    /// no insignificant whitespace, strings escaped as ECMAScript <c>JSON.stringify</c> does, and numbers written
    /// as ECMAScript <c>Number.prototype.toString</c> writes an IEEE 754 double.
    /// </summary>
    public static class JsonCanonicalizer
    {
        // The same nesting cap as the decoders' JSON and YAML text (PayloadDecoder.MaxTextNesting), so the
        // canonical form of any graph a decoder accepted can be computed.
        private const int MaxDepth = PayloadDecoder.MaxTextNesting;

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        /// <summary>Canonicalizes UTF-8 JSON and returns the canonical UTF-8 bytes.</summary>
        /// <param name="utf8Json">One JSON value, UTF-8, with no duplicate keys.</param>
        /// <exception cref="FormatException">The input is not valid JSON, repeats a key, holds a number that is not a
        /// finite double, or holds a string that is not valid Unicode. JCS defines no output for these.</exception>
        public static byte[] Canonicalize(ReadOnlySpan<byte> utf8Json)
        {
            try
            {
                JsonDuplicateKeyCheck.Check(utf8Json, MaxDepth);
            }
            catch (RefusalException ex)
            {
                throw new FormatException(ex.Message, ex);
            }

            var options = new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = MaxDepth + 1,
            };

            var sb = new StringBuilder();
            try
            {
                using (JsonDocument document = JsonDocument.Parse(utf8Json.ToArray(), options))
                {
                    Write(document.RootElement, sb);
                }
            }
            catch (JsonException ex)
            {
                throw new FormatException("JSON is not well formed: " + ex.Message, ex);
            }
            catch (InvalidOperationException ex)
            {
                throw new FormatException("JSON string is not valid Unicode: " + ex.Message, ex);
            }

            return StrictUtf8.GetBytes(sb.ToString());
        }

        /// <summary>Canonicalizes JSON text and returns the canonical text.</summary>
        /// <param name="json">One JSON value with no duplicate keys.</param>
        /// <exception cref="FormatException">See <see cref="Canonicalize(ReadOnlySpan{byte})"/>.</exception>
        public static string Canonicalize(string json)
        {
            if (json == null)
            {
                throw new ArgumentNullException(nameof(json));
            }

            byte[] utf8;
            try
            {
                utf8 = StrictUtf8.GetBytes(json);
            }
            catch (EncoderFallbackException ex)
            {
                throw new FormatException("JSON text is not valid Unicode: " + ex.Message, ex);
            }

            return StrictUtf8.GetString(Canonicalize(utf8));
        }

        private static void Write(JsonElement element, StringBuilder sb)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    var members = new List<KeyValuePair<string, JsonElement>>();
                    foreach (JsonProperty property in element.EnumerateObject())
                    {
                        members.Add(new KeyValuePair<string, JsonElement>(property.Name, property.Value));
                    }

                    // Ordinal comparison of .NET strings is comparison of UTF-16 code units, which is what JCS asks for.
                    members.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));

                    sb.Append('{');
                    for (int i = 0; i < members.Count; i++)
                    {
                        if (i > 0)
                        {
                            sb.Append(',');
                        }

                        WriteString(members[i].Key, sb);
                        sb.Append(':');
                        Write(members[i].Value, sb);
                    }

                    sb.Append('}');
                    break;

                case JsonValueKind.Array:
                    sb.Append('[');
                    bool first = true;
                    foreach (JsonElement item in element.EnumerateArray())
                    {
                        if (!first)
                        {
                            sb.Append(',');
                        }

                        first = false;
                        Write(item, sb);
                    }

                    sb.Append(']');
                    break;

                case JsonValueKind.String:
                    WriteString(element.GetString()!, sb);
                    break;

                case JsonValueKind.Number:
                    sb.Append(SerializeNumber(ParseDouble(element.GetRawText())));
                    break;

                case JsonValueKind.True:
                    sb.Append("true");
                    break;

                case JsonValueKind.False:
                    sb.Append("false");
                    break;

                case JsonValueKind.Null:
                    sb.Append("null");
                    break;

                default:
                    throw new FormatException("Unexpected JSON value kind " + element.ValueKind + ".");
            }
        }

        private static double ParseDouble(string raw)
        {
            double value;
            try
            {
                value = double.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
            }
            catch (OverflowException ex)
            {
                throw new FormatException("JSON number " + raw + " is outside the range of a double.", ex);
            }

            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new FormatException("JSON number " + raw + " is outside the range of a double.");
            }

            return value;
        }

        /// <summary>Writes a string as ECMAScript JSON.stringify does. Unpaired surrogates are refused, as RFC 8785 requires.</summary>
        internal static void WriteString(string value, StringBuilder sb)
        {
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\b':
                        sb.Append("\\b");
                        break;
                    case '\f':
                        sb.Append("\\f");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u00").Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
                        }
                        else if (char.IsHighSurrogate(c))
                        {
                            if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                            {
                                throw new FormatException("JSON string holds an unpaired surrogate.");
                            }

                            sb.Append(c).Append(value[i + 1]);
                            i++;
                        }
                        else if (char.IsLowSurrogate(c))
                        {
                            throw new FormatException("JSON string holds an unpaired surrogate.");
                        }
                        else
                        {
                            sb.Append(c);
                        }

                        break;
                }
            }

            sb.Append('"');
        }

        /// <summary>
        /// Writes a finite double as ECMAScript Number.prototype.toString does (ECMA-262, Number::toString),
        /// which is the number form RFC 8785 requires.
        /// </summary>
        internal static string SerializeNumber(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new FormatException("NaN and Infinity have no JSON form.");
            }

            if (value == 0)
            {
                return "0"; // Also -0.
            }

            string sign = value < 0 ? "-" : string.Empty;
            ShortestDigits(Math.Abs(value), out string digits, out int n);
            int k = digits.Length;

            // value = 0.d1d2...dk x 10^n
            string body;
            if (k <= n && n <= 21)
            {
                body = digits + new string('0', n - k);
            }
            else if (0 < n && n <= 21)
            {
                body = digits.Substring(0, n) + "." + digits.Substring(n);
            }
            else if (-6 < n && n <= 0)
            {
                body = "0." + new string('0', -n) + digits;
            }
            else
            {
                int e = n - 1;
                string mantissa = k == 1 ? digits : digits.Substring(0, 1) + "." + digits.Substring(1);
                body = mantissa + "e" + (e >= 0 ? "+" : "-") + Math.Abs(e).ToString(CultureInfo.InvariantCulture);
            }

            return sign + body;
        }

        /// <summary>
        /// The shortest decimal digits that read back as <paramref name="positive"/>, with no leading or trailing
        /// zeros, and n such that the value is 0.digits x 10^n.
        /// </summary>
        private static void ShortestDigits(double positive, out string digits, out int n)
        {
#if NET
            // .NET Core 3.0 and later: "R" is the shortest string that round-trips, correctly rounded.
            Decompose(positive.ToString("R", CultureInfo.InvariantCulture), out digits, out n);
#else
            // netstandard2.0 may run on .NET Framework, whose "R" is not always the shortest. Take the first
            // precision whose correctly rounded form reads back as the same double.
            for (int precision = 1; precision <= 17; precision++)
            {
                string candidate = positive.ToString("E" + (precision - 1), CultureInfo.InvariantCulture);
                if (double.Parse(candidate, NumberStyles.Float, CultureInfo.InvariantCulture) == positive)
                {
                    Decompose(candidate, out digits, out n);
                    return;
                }
            }

            Decompose(positive.ToString("E16", CultureInfo.InvariantCulture), out digits, out n);
#endif
        }

        /// <summary>Splits "123.45", "1.5E-07" or "1.000E+005" into significant digits and n (value = 0.digits x 10^n).</summary>
        internal static void Decompose(string text, out string digits, out int n)
        {
            int exponent = 0;
            int e = text.IndexOfAny(new[] { 'E', 'e' });
            string mantissa = text;
            if (e >= 0)
            {
                exponent = int.Parse(text.Substring(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                mantissa = text.Substring(0, e);
            }

            int point = mantissa.IndexOf('.');
            string all = point >= 0 ? mantissa.Remove(point, 1) : mantissa;
            int pointPosition = point >= 0 ? point : mantissa.Length;

            int leading = 0;
            while (leading < all.Length - 1 && all[leading] == '0')
            {
                leading++;
            }

            all = all.Substring(leading);
            pointPosition -= leading;

            all = all.TrimEnd('0');
            if (all.Length == 0)
            {
                throw new FormatException("Zero has no significant digits.");
            }

            digits = all;
            n = pointPosition + exponent;
        }
    }
}
