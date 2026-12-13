// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

using System;

namespace IF.Scenario.Proto.Internal
{
    /// <summary>
    /// Carries a refusal out of the internal checks. It never leaves the assembly:
    /// <see cref="PayloadDecoder.DecodeStrict"/> turns it into a <see cref="PayloadDecodeResult"/>.
    /// </summary>
    internal sealed class RefusalException : Exception
    {
        public RefusalException(RefusalCode code, string reason)
            : base(reason)
        {
            Code = code;
        }

        public RefusalCode Code { get; }
    }
}
