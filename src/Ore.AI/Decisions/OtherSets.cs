// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions;

/// <summary>When <see cref="UseAbilities"/> changes to another set of weapons. The set whose best ability weighs most is taken, and then an ability of that
/// one. What weighs the same with both sets does not count.</summary>
public sealed record OtherSets
{
    /// <summary>By which share the best ability of another set has to weigh more than that of the set in hand before it is changed.</summary>
    public double ShareToSwitch { get; init; } = 0.25;

    /// <summary>For how long a set stays in hand at least, whoever has chosen it.</summary>
    public float LeastSeconds { get; init; }

    internal string? FindFault() =>
        !(ShareToSwitch >= 0 && double.IsFinite(ShareToSwitch)) ? "'otherSets.shareToSwitch' is 0 or more, and finite"
        : !(LeastSeconds >= 0 && float.IsFinite(LeastSeconds)) ? "'otherSets.leastSeconds' is 0 or more, and finite"
        : null;
}
