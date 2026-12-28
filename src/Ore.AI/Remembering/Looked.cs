// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.AI.Remembering;

/// <summary>An observer looks, and brings everybody whom they know up to date.</summary>
/// <param name="Observer">Who looks.</param>
/// <param name="Range">How far they see whom they know, or 0 if they see nobody.</param>
/// <param name="Near">The distance that matters to them, or 0.</param>
internal readonly record struct Looked(EntityId Observer, float Range, float Near);
