// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Things;

/// <summary>How far a <see cref="Cooldown"/> is, such as for a bar.</summary>
/// <param name="Seconds">The seconds until it is over.</param>
/// <param name="Of">How long it lasts as a whole.</param>
public readonly record struct CooldownLeft(float Seconds, float Of);
