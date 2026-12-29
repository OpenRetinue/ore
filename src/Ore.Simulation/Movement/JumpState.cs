// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Movement;

/// <param name="Steps">How many have passed, also those in which it was led out of others after it had landed.</param>
/// <param name="Takeoff">Where it was before the first step.</param>
/// <param name="Landing">Where it comes down, as far as is known now. On a deck it goes along with it, and so does the takeoff.</param>
/// <param name="IsPut">Whether the body was put somewhere else, so that it does not land any more.</param>
internal readonly record struct JumpState(long Steps, KeptPlace Takeoff, KeptPlace Landing, bool IsPut);
