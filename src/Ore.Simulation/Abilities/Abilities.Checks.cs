// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

public sealed partial class Abilities
{
    /// <summary>Why somebody cannot use an ability, or null. All who ask for it go through this one order, so a new check counts for each of them
    /// that does not leave it out.</summary>
    internal Refusal? CheckInOrder(in AbilityUseToCheck use, AbilityChecks leftOut)
    {
        (WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget? target) = use;
        AbilityWeighing? kept = use.Weighing;
        // To end what it has left behind costs nothing.
        if (kept?.TurnsOff ?? TurnsOff(world, user, ability))
        {
            leftOut |= AbilityChecks.Needs | AbilityChecks.Price;
        }
        if (target is null)
        {
            leftOut |= AbilityChecks.Target | AbilityChecks.Least | AbilityChecks.Reach | AbilityChecks.Weight | AbilityChecks.Room;
        }
        AbilityTarget aim = target.GetValueOrDefault();
        return (Leaves(leftOut, AbilityChecks.Ordered) ? null : CheckThatItIsOrdered(ability))
            ?? (Leaves(leftOut, AbilityChecks.User) ? null : kept is null ? CheckUser(world, user, ability) : kept.Cannot)
            ?? (Leaves(leftOut, AbilityChecks.Holds) ? null : kept is null ? CheckHolds(world, user, ability, use.By) : kept.Held)
            ?? (Leaves(leftOut, AbilityChecks.Target) ? null : CheckTarget(world, user, ability, aim))
            ?? (Leaves(leftOut, AbilityChecks.Item) ? null : CheckItem(world, user, ability, use.Item))
            ?? (Leaves(leftOut, AbilityChecks.Needs) ? null : kept is null ? CheckNeeds(world, user, ability, target, use.Harm) : kept.CheckNeeds(target))
            ?? (Leaves(leftOut, AbilityChecks.Needs) || !PlanOf(ability).NamesHeld || world.TryFindLiftedBy(user, out _) ? null : HoldsNobody)
            ?? (Leaves(leftOut, AbilityChecks.Needs) ? null : CheckPlaces(world, ability))
            ?? (Leaves(leftOut, AbilityChecks.Price) ? null : kept is null ? Prices.CheckPrice(world, user, ability) : kept.Price)
            ?? (Leaves(leftOut, AbilityChecks.Missing) ? null : CheckMissing(world, user, ability, use.Item, target))
            ?? (Leaves(leftOut, AbilityChecks.Least) ? null : kept is null ? CheckLeast(world, user, ability, aim) : kept.CheckLeast(aim))
            ?? (Leaves(leftOut, AbilityChecks.Reach) ? null : CheckReach(world, user, ability, aim, use.HasSpareRange, use.Item, use.Blow))
            ?? (Leaves(leftOut, AbilityChecks.Weight) ? null : CheckAttackWeight(world, user, ability))
            ?? (Leaves(leftOut, AbilityChecks.Room) ? null : CheckRoom(world, user, ability, aim));
    }

    private Refusal? CheckPlaces(WorldView world, AbilityDefinition ability)
    {
        IReadOnlyList<PlannedShooting> shots = PlanOf(ability).AllFromPlaces;
        for (int index = 0; index < shots.Count; index++)
        {
            if (!shots[index].HasPlace(world))
            {
                return PlaceIsGone;
            }
        }
        return null;
    }

    private static bool Leaves(AbilityChecks leftOut, AbilityChecks check) => (leftOut & check) != 0;

    /// <summary>What holds somebody back from an ability, as from any action.</summary>
    internal Refusal? CheckHolds(WorldView world, EntityId user, AbilityDefinition ability, EntityId by) =>
        !ability.UsableWhileHeld && world.CheckHolds(new Attach(user, PlanOf(ability).HoldProbe), by) is { } held
            ? held with { Kind = AbilityReasons.CannotAct } : null;

    // A weight that is no number fails the order here. Later nobody would end it.
    private Refusal? CheckAttackWeight(WorldView world, EntityId user, AbilityDefinition ability)
    {
        _ = GetAttackWeight(world, user, ability);
        return null;
    }
}
