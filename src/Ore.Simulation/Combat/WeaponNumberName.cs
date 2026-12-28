// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Combat;

/// <summary>One of <see cref="WeaponNumbers.Numbers"/>, as formulas name it. Nothing defines it: it is there as soon as a weapon has it.</summary>
public sealed record WeaponNumberName(DefinitionId Id) : IDefinition;
