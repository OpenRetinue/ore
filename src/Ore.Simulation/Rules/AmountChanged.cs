// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>An amount of the target is another one now, whether an operation changed it, an answer paid from it or its maximum
/// fell. It is told once for each operation, after its other events. Life has its own event.</summary>
public readonly record struct AmountChanged(Amount Amount, double Before, double After);
