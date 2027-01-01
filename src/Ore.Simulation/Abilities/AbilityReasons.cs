// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Combat;

namespace Ore.Simulation.Abilities;

/// <summary>The kinds of <see cref="Rules.Refusal"/> with which an ability is refused, for a button that shows them. Beside these there are the
/// reasons of <see cref="AbilityDefinition.Needs"/> and <c>ore:gone</c>.</summary>
public static class AbilityReasons
{
    /// <summary>The user is down, dead, away or held, or a condition stops this ability.</summary>
    public static readonly DefinitionId CannotAct = new("abilities:cannot_act");

    /// <summary>It is not for such a target, such as for the dead or for a point.</summary>
    public static readonly DefinitionId WrongTarget = new("abilities:wrong_target");

    /// <summary><see cref="Rules.Refusal.Number"/> has the seconds that are left.</summary>
    public static readonly DefinitionId CoolingDown = new("abilities:cooling_down");

    /// <summary><see cref="Rules.Refusal.Number"/> has what it costs, and <see cref="Rules.Refusal.Of"/> the name of the amount.</summary>
    public static readonly DefinitionId TooExpensive = new("abilities:too_expensive");

    /// <summary>It spends something that is not full. <see cref="Rules.Refusal.Number"/> has the full amount, and
    /// <see cref="Rules.Refusal.Of"/> its name.</summary>
    public static readonly DefinitionId NotFull = new("abilities:not_full");

    /// <summary>The user has changed their group in the moment in which it was to pay.</summary>
    public static readonly DefinitionId GroupChanged = new("abilities:group_changed");

    /// <summary>The target is nearer than <see cref="AbilityRange.Least"/>.</summary>
    public static readonly DefinitionId TooNear = new("abilities:too_near");

    /// <summary>The target is farther than <see cref="AbilityRange.Most"/>, and the user does not go there.</summary>
    public static readonly DefinitionId TooFar = new("abilities:too_far");

    /// <summary>Something is between the user and the target.</summary>
    public static readonly DefinitionId NoSight = new("abilities:no_sight");

    /// <summary>A thing of a level at which its shots begin is not in the world.</summary>
    public static readonly DefinitionId NoPlace = new("abilities:no_place");

    /// <summary>What it creates has a body, and there is no free ground for it near the target, see <see cref="AbilityLeaves.Within"/>.</summary>
    public static readonly DefinitionId NoRoom = new("abilities:no_room");

    /// <summary>The user cannot get there, or something else moves them.</summary>
    public static readonly DefinitionId NoWay = new("abilities:no_way");

    /// <summary>Enough of what it leaves behind is there. <see cref="Rules.Refusal.Number"/> has how many there can be.</summary>
    public static readonly DefinitionId Limit = new("abilities:limit");

    /// <summary>It could be used, but a brain has no reason to, see <see cref="AbilityAi"/>.</summary>
    public static readonly DefinitionId NoUse = new("abilities:no_use");

    /// <summary>An event starts it, and not an order.</summary>
    public static readonly DefinitionId OnlyReacts = new("abilities:only_reacts");

    /// <summary>Harm has ended it.</summary>
    public static readonly DefinitionId Interrupted = new("abilities:interrupted");
}
