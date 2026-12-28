// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Whether a hold leaves an order alone. It may depend only on what it is given.</summary>
/// <param name="order">The order, which may have arrived long ago.</param>
/// <param name="world">Reads the world.</param>
public delegate bool HoldExemption(in Attach order, WorldView world);
