// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.References;

/// <summary>A converter of values that are <see cref="IHoldsReferences"/>.</summary>
internal interface IReadsReferences
{
    /// <summary>The kinds of definition that its values can refer to.</summary>
    IEnumerable<Type> Kinds { get; }
}
