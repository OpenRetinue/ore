// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

using Ore.Simulation.Actors;

namespace Ore.Simulation.Combat;

/// <summary>The amount that was drawn for a part of some harm, before resistance.</summary>
public readonly record struct DrawnHarm(DefinitionId Kind, double Amount);
