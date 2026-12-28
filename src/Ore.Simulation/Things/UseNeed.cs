// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Things;

/// <summary>Something that has to hold before somebody can use a thing.</summary>
/// <param name="If">The condition.</param>
/// <param name="Reason">The name of the reason if it does not hold, for what the player is told.</param>
public sealed record UseNeed(Condition If, DefinitionId Reason);
