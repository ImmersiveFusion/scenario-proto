// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace IF.Scenario.Proto.Tests
{
    /// <summary>Finds the repository root, which holds immersivefusion/ and conformance/.</summary>
    internal static class RepoPaths
    {
        private static readonly Lazy<string> RootLazy = new Lazy<string>(FindRoot);

        public static string Root => RootLazy.Value;

        public static string ConformanceManifest => Path.Combine(Root, "conformance", "manifest.json");

        private static string FindRoot()
        {
            string? baked = typeof(RepoPaths).Assembly
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "ScenarioProtoRepoRoot")?.Value;

            if (!string.IsNullOrEmpty(baked) && IsRoot(baked!))
            {
                return Path.GetFullPath(baked!);
            }

            // Fallback: walk up from the test binaries.
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                if (IsRoot(dir.FullName))
                {
                    return dir.FullName;
                }
            }

            throw new InvalidOperationException(
                "Cannot find the repository root (a folder holding immersivefusion/proto). Baked path: '" + baked + "'.");
        }

        private static bool IsRoot(string path) =>
            Directory.Exists(Path.Combine(path, "immersivefusion", "proto"));
    }
}
