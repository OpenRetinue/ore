// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Attributes;

namespace Ore.Simulation.Growth;

/// <summary>Content by which somebody gains experience.</summary>
internal interface ITrains
{
    IEnumerable<DefinitionReference<AttributeDefinition>?> Trained { get; }
}
