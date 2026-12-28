// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Definitions;

/// <summary>An item as <c>holds</c> and <c>wears</c> name it: by its id, or by one of <see cref="EntityDefinition.Marks"/> for every item that has it.</summary>
public sealed record ItemName(DefinitionId Id) : IDefinition;
