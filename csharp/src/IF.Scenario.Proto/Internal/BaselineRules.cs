// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using IF.Scenario.Proto.Baseline.V1Development;

namespace IF.Scenario.Proto.Internal
{
    /// <summary>
    /// Keeps the baseline free of chaos in meaning (docs/specification.md). Attribute keys are data, so the
    /// proto lint cannot see them; the decoder checks them.
    /// </summary>
    /// <remarks>
    /// The graph must be present. Every attribute list in the baseline graph is checked: graph, service
    /// resource, operation and call. Only the key of each attribute in those lists counts: a key inside an
    /// attribute's value (a kvlist) is data. The baseline has no span status field, so the only way it can set
    /// span status is through the attributes OpenTelemetry uses to carry status outside OTLP
    /// (<c>otel.status_code</c>, <c>otel.status_description</c>); those are refused as setting span status.
    /// </remarks>
    internal static class BaselineRules
    {
        private static readonly HashSet<string> ForbiddenKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "http.response.status_code",
            "rpc.grpc.status_code",
            "error.type",
        };

        private static readonly HashSet<string> StatusKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "otel.status_code",
            "otel.status_description",
        };

        private const string ExceptionPrefix = "exception.";

        public static void Check(Graph? graph)
        {
            if (graph == null)
            {
                throw new RefusalException(RefusalCode.BaselineMissing, "The payload has no baseline graph.");
            }

            // `var` keeps this file independent of the namespace buf.gen.yaml gives the OpenTelemetry KeyValue type.
            foreach (var attribute in graph.Attributes)
            {
                CheckKey(attribute.Key, "Graph.attributes");
            }

            for (int s = 0; s < graph.Services.Count; s++)
            {
                Service service = graph.Services[s];
                string servicePath = "Graph.services[" + s + "]";

                if (service.Resource != null)
                {
                    foreach (var attribute in service.Resource.Attributes)
                    {
                        CheckKey(attribute.Key, servicePath + ".resource.attributes");
                    }
                }

                for (int o = 0; o < service.Operations.Count; o++)
                {
                    foreach (var attribute in service.Operations[o].Attributes)
                    {
                        CheckKey(attribute.Key, servicePath + ".operations[" + o + "].attributes");
                    }
                }
            }

            for (int c = 0; c < graph.Calls.Count; c++)
            {
                foreach (var attribute in graph.Calls[c].Attributes)
                {
                    CheckKey(attribute.Key, "Graph.calls[" + c + "].attributes");
                }
            }
        }

        /// <summary>Returns the refusal for a baseline attribute key, or null when the key is allowed.</summary>
        internal static RefusalCode? Classify(string key)
        {
            if (StatusKeys.Contains(key))
            {
                return RefusalCode.BaselineSetsSpanStatus;
            }

            if (ForbiddenKeys.Contains(key) || key.StartsWith(ExceptionPrefix, StringComparison.Ordinal))
            {
                return RefusalCode.BaselineForbiddenAttribute;
            }

            return null;
        }

        private static void CheckKey(string key, string path)
        {
            if (key.Length == 0)
            {
                throw new RefusalException(RefusalCode.BaselineForbiddenAttribute, "A baseline attribute in " + path + " has an empty key.");
            }

            RefusalCode? code = Classify(key);
            if (code == RefusalCode.BaselineSetsSpanStatus)
            {
                throw new RefusalException(code.Value, "The baseline sets span status through \"" + key + "\" in " + path + ".");
            }

            if (code != null)
            {
                throw new RefusalException(code.Value, "The baseline uses the attribute \"" + key + "\" in " + path + "; only chaos may set it.");
            }
        }
    }
}
