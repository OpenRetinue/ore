// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Abilities;

/// <summary>How long a use of an ability takes, as it begins.</summary>
/// <param name="WindUp">The seconds until the effect.</param>
/// <param name="Lasts">The seconds for which it goes on after that, also to shoot one after the other.</param>
/// <param name="Recovery">The seconds from there to the end.</param>
public readonly record struct AbilityTimes(float WindUp, float Lasts, float Recovery);
