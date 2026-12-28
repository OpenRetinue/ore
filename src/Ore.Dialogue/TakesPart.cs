// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <summary>Keeps its owner in a talk. It ends when they are down, dead or gone, and the talk hears of it.</summary>
/// <param name="IsHeld">Whether they do nothing else meanwhile.</param>
/// <param name="Cast">Who has which role. Only the one on the speaker has it.</param>
internal sealed record TakesPart(bool IsHeld, IReadOnlyList<CastMember>? Cast = null) : RuleParameters;

internal sealed record CastMember(string Role, EntityId Who);
