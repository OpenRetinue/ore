// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Another rule arrived in the stack and renewed this one, as <see cref="StackAnswer.Renew"/> says, or the rule that attached this one, as <see cref="StackAnswer.ReachesStarted"/> says.</summary>
/// <param name="Source">Who attached the arriving rule, or the default for nobody.</param>
public readonly record struct Renewed(EntityId Source);
