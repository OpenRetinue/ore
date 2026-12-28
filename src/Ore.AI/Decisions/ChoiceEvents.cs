// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions;

/// <summary>Events after which a choice wants to be asked again soon, after the reaction time of the brain, rather than at its next
/// period. A brain reacts to such an event only if one of its choices names it. A choice may read what an event changes and still not
/// name it, if its answer can wait for the period.</summary>
[Flags]
public enum ChoiceEvents
{
    /// <summary>No event.</summary>
    None = 0,

    /// <summary>The group of the actor has another leader.</summary>
    LeaderChanged = 1,

    /// <summary>A shot of an enemy is aimed at the actor. A choice of the engine need not name it: the brain sees whether what it weighs reads
    /// <c>seconds_to_shot</c>.</summary>
    ShotAimed = 2,

    /// <summary>A sign of what an enemy is going to do has appeared near the actor. A choice of the engine need not name it: the brain sees whether what it weighs reads
    /// <c>seconds_to_impact</c>.</summary>
    TelegraphAppeared = 4,

    /// <summary>An enemy winds up for a blow at the actor, who has noticed it. A choice of the engine need not name it: the brain sees whether what it weighs reads
    /// <c>seconds_to_blow</c>.</summary>
    BlowAimed = 8,
}
