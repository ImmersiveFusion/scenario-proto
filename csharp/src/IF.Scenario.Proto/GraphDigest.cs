// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Security.Cryptography;
using System.Text;
using Google.Protobuf;
using IF.Scenario.Proto.Baseline.V1Development;

namespace IF.Scenario.Proto
{
    /// <summary>
    /// The graph digest (docs/specification.md): ProtoJSON of the <c>Graph</c> with fixed options, canonicalized
    /// by RFC 8785 (JCS), hashed with SHA-256, written as lowercase hex.
    /// </summary>
    /// <remarks>
    /// Compute it only on a graph that came from an accepted <see cref="PayloadDecoder.DecodeStrict"/>: an input
    /// the decoder refuses never has a digest. The ProtoJSON options are JSON (lowerCamelCase) field names,
    /// no unpopulated fields, and enum values as names. The Go reference computes the same bytes.
    /// </remarks>
    public static class GraphDigest
    {
        private static readonly JsonFormatter Formatter = new JsonFormatter(
            JsonFormatter.Settings.Default
                .WithPreserveProtoFieldNames(false)
                .WithFormatDefaultValues(false)
                .WithFormatEnumsAsIntegers(false));

        /// <summary>Returns the lowercase hex SHA-256 graph digest.</summary>
        /// <param name="graph">The baseline graph of an accepted payload.</param>
        public static string Compute(Graph graph)
        {
            if (graph == null)
            {
                throw new ArgumentNullException(nameof(graph));
            }

            byte[] canonical = CanonicalBytes(graph);
            using (SHA256 sha = SHA256.Create())
            {
                return ToLowerHex(sha.ComputeHash(canonical));
            }
        }

        /// <summary>Returns the RFC 8785 canonical UTF-8 bytes the digest hashes, for debugging a mismatch.</summary>
        /// <param name="graph">The baseline graph of an accepted payload.</param>
        public static byte[] CanonicalBytes(Graph graph)
        {
            if (graph == null)
            {
                throw new ArgumentNullException(nameof(graph));
            }

            string protoJson = Formatter.Format(graph);
            return JsonCanonicalizer.Canonicalize(Encoding.UTF8.GetBytes(protoJson));
        }

        internal static string ToLowerHex(byte[] bytes)
        {
            const string digits = "0123456789abcdef";
            var chars = new char[bytes.Length * 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                chars[i * 2] = digits[bytes[i] >> 4];
                chars[(i * 2) + 1] = digits[bytes[i] & 0xF];
            }

            return new string(chars);
        }
    }
}
