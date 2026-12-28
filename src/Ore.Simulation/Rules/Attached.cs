// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Told to a rule once, when it was attached, or if it was attached asleep, when it wakes for the first time. It is not
/// told again after a load.</summary>
public readonly record struct Attached;
