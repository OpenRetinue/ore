// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;

namespace Ore;

/// <summary>Marks code whose steps must allocate nothing, which a test looks for in the compiled code. Each module that marks code compiles this
/// file in, so that no game sees the attribute.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Property)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The test looks for this name.")]
internal sealed class NoAllocation : Attribute;

/// <summary>Leaves out of the check the code that is marked, or that is in a class that is marked.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Property)]
internal sealed class IgnoreAllocation : Attribute;
