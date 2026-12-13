// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;
using PayloadMessage = IF.Scenario.Proto.Payload.V1Development.Payload;

namespace IF.Scenario.Proto
{
    /// <summary>
    /// The outcome of <see cref="PayloadDecoder.DecodeStrict"/>: either an accepted <c>Payload</c>, or a refusal
    /// with a code and a reason. A refusal is a normal result, never an exception.
    /// </summary>
    public sealed class PayloadDecodeResult
    {
        private PayloadDecodeResult(PayloadMessage? payload, RefusalCode? code, string? reason)
        {
            Payload = payload;
            Code = code;
            Reason = reason;
        }

        /// <summary>True when the input passed every strict rule and <see cref="Payload"/> is set.</summary>
        public bool IsAccepted => Payload != null;

        /// <summary>True when the input was refused; <see cref="Code"/> and <see cref="Reason"/> say why.</summary>
        public bool IsRefused => Payload == null;

        /// <summary>The decoded payload when accepted; otherwise null.</summary>
        public PayloadMessage? Payload { get; }

        /// <summary>The refusal code when refused; otherwise null.</summary>
        public RefusalCode? Code { get; }

        /// <summary>A human-readable refusal reason, with the location when one is known; otherwise null.</summary>
        public string? Reason { get; }

        internal static PayloadDecodeResult Accept(PayloadMessage payload) =>
            new PayloadDecodeResult(payload ?? throw new ArgumentNullException(nameof(payload)), null, null);

        internal static PayloadDecodeResult Refuse(RefusalCode code, string reason) =>
            new PayloadDecodeResult(null, code, reason);

        /// <inheritdoc />
        public override string ToString() =>
            IsAccepted ? "Accepted" : "Refused (" + Code + "): " + Reason;
    }
}
