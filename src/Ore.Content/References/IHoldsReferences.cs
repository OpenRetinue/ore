// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.References;

/// <summary>A value that a converter reads and that has references inside.</summary>
internal interface IHoldsReferences
{
    IEnumerable<IDefinitionReference> References { get; }
}
