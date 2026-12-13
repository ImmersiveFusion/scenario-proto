// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using IF.Scenario.Proto.Baseline.V1Development;
using Xunit;

namespace IF.Scenario.Proto.Tests
{
    /// <summary>
    /// Runs every golden vector in conformance/manifest.json through <see cref="PayloadDecoder.DecodeStrict"/>
    /// and checks <c>expect.csharp_decode_strict</c>, plus the graph digest when the vector states one. Every vector
    /// the Go baseline reader accepts must state one.
    /// </summary>
    public class ConformanceTests
    {
        private static readonly Lazy<IReadOnlyList<Vector>> Vectors = new Lazy<IReadOnlyList<Vector>>(LoadVectors);

        public static IEnumerable<object[]> VectorNames()
        {
            try
            {
                return Vectors.Value.Select(v => new object[] { v.Name }).ToList();
            }
            catch (Exception)
            {
                // Manifest_is_present_and_valid reports the cause; a theory with no data also fails.
                return new List<object[]>();
            }
        }

        [Fact]
        public void Manifest_is_present_and_valid()
        {
            Assert.True(
                File.Exists(RepoPaths.ConformanceManifest),
                "Missing " + RepoPaths.ConformanceManifest + ". The conformance vectors are part of the repository.");

            IReadOnlyList<Vector> vectors = Vectors.Value;
            Assert.NotEmpty(vectors);

            string[] duplicates = vectors.GroupBy(v => v.Name, StringComparer.Ordinal)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToArray();
            Assert.True(duplicates.Length == 0, "Duplicate vector names: " + string.Join(", ", duplicates));
        }

        [Theory]
        [MemberData(nameof(VectorNames))]
        public void Vector_matches_its_csharp_expectation(string name)
        {
            Vector vector = Vectors.Value.Single(v => v.Name == name);

            Assert.True(vector.Subject == "payload", "Vector " + name + ": unsupported subject \"" + vector.Subject + "\"; DecodeStrict reads a full Payload.");

            Assert.True(
                vector.GoExpect != "accept" || vector.GraphSha256 != null,
                "Vector " + name + ": go_baseline_strict accepts it, so the manifest must give graph_sha256 (make conformance-update).");

            byte[] bytes = ReadVectorBytes(vector);
            PayloadDecodeResult result = PayloadDecoder.DecodeStrict(bytes, vector.Format);

            string context = "Vector " + name + " (" + vector.File + "): expected " + vector.Expect
                + (vector.Refusal != null ? " (manifest refusal: " + vector.Refusal + ")" : string.Empty)
                + ", got " + result + ".";

            switch (vector.Expect)
            {
                case "accept":
                    Assert.True(result.IsAccepted, context);
                    break;
                case "refuse":
                    Assert.True(result.IsRefused, context);
                    Assert.True(vector.GraphSha256 == null, "Vector " + name + ": a refused input never has a digest, but the manifest gives graph_sha256.");
                    break;
                default:
                    Assert.Fail("Vector " + name + ": expect.csharp_decode_strict must be \"accept\" or \"refuse\", not \"" + vector.Expect + "\".");
                    break;
            }

            if (vector.GraphSha256 != null && result.IsAccepted)
            {
                Graph graph = result.Payload!.Baseline ?? new Graph();
                string actual = GraphDigest.Compute(graph);
                Assert.True(
                    vector.GraphSha256 == actual,
                    "Vector " + name + ": graph digest mismatch. Expected " + vector.GraphSha256 + ", got " + actual
                    + ". Canonical form: " + System.Text.Encoding.UTF8.GetString(GraphDigest.CanonicalBytes(graph)));
            }
        }

        private static byte[] ReadVectorBytes(Vector vector)
        {
            string path = ResolveVectorPath(vector.File);
            if (vector.Format != PayloadFormat.Binary)
            {
                return File.ReadAllBytes(path);
            }

            // Binary vectors are stored as lowercase hex text; whitespace is ignored.
            string hex = new string(File.ReadAllText(path).Where(c => !char.IsWhiteSpace(c)).ToArray());
            Assert.True(hex.Length % 2 == 0, "Vector file " + vector.File + ": odd number of hex digits.");
            Assert.True(hex.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')), "Vector file " + vector.File + ": not lowercase hex.");
            return Convert.FromHexString(hex);
        }

        private static string ResolveVectorPath(string file)
        {
            string conformanceDir = Path.GetDirectoryName(RepoPaths.ConformanceManifest)!;
            string[] candidates =
            {
                Path.Combine(conformanceDir, file),
                Path.Combine(RepoPaths.Root, file),
            };

            string? found = candidates.FirstOrDefault(File.Exists);
            Assert.True(found != null, "Vector file not found: " + file + " (looked in " + string.Join(", ", candidates) + ").");
            return found!;
        }

        private static IReadOnlyList<Vector> LoadVectors()
        {
            using JsonDocument manifest = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.ConformanceManifest));
            var vectors = new List<Vector>();
            foreach (JsonElement v in manifest.RootElement.GetProperty("vectors").EnumerateArray())
            {
                JsonElement expect = v.GetProperty("expect");
                vectors.Add(new Vector(
                    name: v.GetProperty("name").GetString()!,
                    file: v.GetProperty("file").GetString()!,
                    format: ParseFormat(v.GetProperty("format").GetString()!),
                    subject: v.GetProperty("subject").GetString()!,
                    expect: expect.GetProperty("csharp_decode_strict").GetString()!,
                    goExpect: expect.GetProperty("go_baseline_strict").GetString()!,
                    refusal: OptionalString(v, "refusal"),
                    graphSha256: OptionalString(v, "graph_sha256")));
            }

            return vectors;
        }

        private static string? OptionalString(JsonElement obj, string name) =>
            obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        private static PayloadFormat ParseFormat(string format) => format switch
        {
            "json" => PayloadFormat.Json,
            "yaml" => PayloadFormat.Yaml,
            "binary" => PayloadFormat.Binary,
            _ => throw new InvalidDataException("Unknown vector format \"" + format + "\"."),
        };

        private sealed class Vector
        {
            public Vector(string name, string file, PayloadFormat format, string subject, string expect, string goExpect, string? refusal, string? graphSha256)
            {
                Name = name;
                File = file;
                Format = format;
                Subject = subject;
                Expect = expect;
                GoExpect = goExpect;
                Refusal = refusal;
                GraphSha256 = graphSha256;
            }

            public string Name { get; }

            public string File { get; }

            public PayloadFormat Format { get; }

            public string Subject { get; }

            public string Expect { get; }

            public string GoExpect { get; }

            public string? Refusal { get; }

            public string? GraphSha256 { get; }
        }
    }
}
