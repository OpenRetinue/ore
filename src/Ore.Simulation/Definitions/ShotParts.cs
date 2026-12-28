// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>What all shots from one definition have in common.</summary>
/// <param name="States">Their states apart from the flight.</param>
/// <param name="Rules">Their rules apart from those that each carries.</param>
internal sealed record ShotParts(StateValue[] States, RuleParameters[] Rules);
