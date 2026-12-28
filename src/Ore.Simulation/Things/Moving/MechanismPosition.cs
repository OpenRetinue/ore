// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Things.Moving;

/// <summary>A position of a <see cref="Mechanism"/>, as <c>goes_to(north_gate, open)</c> names it.</summary>
internal sealed record MechanismPosition(DefinitionId Id) : IDefinition;
