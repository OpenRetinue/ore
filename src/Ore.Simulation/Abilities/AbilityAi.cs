// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;

namespace Ore.Simulation.Abilities;

/// <summary>What a brain has to know to choose an ability. Whoever gives the order themselves is not bound by it.</summary>
public sealed record AbilityAi
{
    /// <summary>When it is of use, such as <c>target.life_share &lt; 0.5</c> for healing. It can read the <c>user</c> and the <c>target</c>.</summary>
    public Condition? If { get; init; }

    /// <summary>How often it is chosen compared with the others that could be used, 1 without it. It can read the <c>user</c> and the
    /// <c>target</c>, and the target for whom it is highest is taken, unless <see cref="Picks"/> says otherwise. With 0 it is not chosen.</summary>
    public Formula? Weight { get; init; }

    /// <summary>How likely it is considered at a beat, from 0 to 1, for a brain that uses abilities only every few seconds. It can read the <c>user</c>. Null for always. Other
    /// brains do not ask for it.</summary>
    public Formula? Chance { get; init; }

    /// <summary>Where a brain aims an ability that takes a point.</summary>
    public AbilityAimsAt AimsAt { get; init; }

    /// <summary>How many its area has to reach.</summary>
    public int Reaches { get; init; } = 1;

    /// <summary>Which of several targets is taken for whom it is of use.</summary>
    public AbilityPicks Picks { get; init; }

    /// <summary>Nobody uses it for a target while another of their group uses it for the same one, or for one that is not farther from it than
    /// this in metres. So two do not heal the same friend or burn the same place. Null for no such limit.</summary>
    public float? Apart { get; init; }

    /// <summary>Whether a player can switch it on and off for a character, who then uses it by themselves. It counts only for a brain that asks for the switches.</summary>
    public bool Autocast { get; init; }
}

/// <param name="Weight">How often it is chosen compared with others, above 0.</param>
/// <param name="Reached">How many its area would reach now, or 1 without an area.</param>
public readonly record struct AbilityWorth(double Weight, int Reached);
