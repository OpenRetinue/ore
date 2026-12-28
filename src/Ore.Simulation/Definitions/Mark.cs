// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Definitions;

/// <summary>One of <see cref="EntityDefinition.Marks"/>, as formulas name it. Nothing defines it: it is there as soon as a definition has it.</summary>
public sealed record Mark(DefinitionId Id) : IDefinition;
