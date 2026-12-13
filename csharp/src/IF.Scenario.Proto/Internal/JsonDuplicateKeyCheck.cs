// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Text.Json;

namespace IF.Scenario.Proto.Internal
{
    /// <summary>
    /// The JSON pre-pass: the input must be exactly one well-formed JSON value (no comments, no trailing commas,
    /// no byte order mark) in which no object repeats a key. Keys are compared after unescaping, so
    /// <c>"a"</c> and <c>"a"</c> are the same key.
    /// </summary>
    internal static class JsonDuplicateKeyCheck
    {
        public static void Check(ReadOnlySpan<byte> utf8Json, int maxDepth)
        {
            if (utf8Json.Length >= 3 && utf8Json[0] == 0xEF && utf8Json[1] == 0xBB && utf8Json[2] == 0xBF)
            {
                throw new RefusalException(RefusalCode.MalformedJson, "JSON input starts with a byte order mark.");
            }

            var options = new JsonReaderOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                // One more than our own limit, so the depth check below reports TooDeep before the reader throws.
                MaxDepth = maxDepth + 1,
            };

            var reader = new Utf8JsonReader(utf8Json, options);

            // One entry per open container: a key set for an object, null for an array.
            var frames = new Stack<HashSet<string>?>();
            bool sawValue = false;

            try
            {
                while (reader.Read())
                {
                    sawValue = true;
                    switch (reader.TokenType)
                    {
                        case JsonTokenType.StartObject:
                            frames.Push(new HashSet<string>(StringComparer.Ordinal));
                            CheckDepth(frames.Count, maxDepth, reader.TokenStartIndex);
                            break;
                        case JsonTokenType.StartArray:
                            frames.Push(null);
                            CheckDepth(frames.Count, maxDepth, reader.TokenStartIndex);
                            break;
                        case JsonTokenType.EndObject:
                        case JsonTokenType.EndArray:
                            frames.Pop();
                            break;
                        case JsonTokenType.PropertyName:
                            string key = reader.GetString()!;
                            HashSet<string>? keys = frames.Peek();
                            if (keys != null && !keys.Add(key))
                            {
                                throw new RefusalException(
                                    RefusalCode.DuplicateKey,
                                    "Duplicate JSON key \"" + key + "\" at byte offset " + reader.TokenStartIndex + ".");
                            }

                            break;
                    }
                }
            }
            catch (JsonException ex)
            {
                throw new RefusalException(RefusalCode.MalformedJson, "JSON is not well formed: " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                // GetString on an escape that is not valid UTF-16, such as a lone surrogate.
                throw new RefusalException(RefusalCode.MalformedJson, "JSON string is not valid: " + ex.Message);
            }

            if (!sawValue)
            {
                throw new RefusalException(RefusalCode.MalformedJson, "JSON input is empty.");
            }
        }

        private static void CheckDepth(int depth, int maxDepth, long offset)
        {
            if (depth > maxDepth)
            {
                throw new RefusalException(
                    RefusalCode.TooDeep,
                    "JSON nesting exceeds " + maxDepth + " at byte offset " + offset + ".");
            }
        }
    }
}
