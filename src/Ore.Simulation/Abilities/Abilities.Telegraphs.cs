// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

public sealed partial class Abilities
{
    internal TellOperation<AbilityTelegraphed> TellTelegraphed { get; } = new(static told => told.Sign);

    internal TellOperation<TelegraphAppeared> TellAppeared { get; } = new(static told => told.Who);

    internal TellOperation<BlowAimed> TellBlowAimed { get; } = new(static told => told.Target);

    internal bool WarnsOfBlows { get; private set; }

    internal bool WarnsAsTheyAppear { get; private set; }

    internal bool WarnsAsSomebodyEnters { get; private set; }

    /// <summary>Says who is told <see cref="TelegraphAppeared"/>, before the game is built. Without it nobody is, and it costs nothing. <c>AddBrain</c> says it for the brains, by the warnings in its
    /// options.</summary>
    /// <param name="asTheyAppear">Whether those near a new sign are.</param>
    /// <param name="asSomebodyEnters">Whether those are whose middle comes into a sign that stands already.</param>
    public void WarnOfTelegraphs(bool asTheyAppear, bool asSomebodyEnters) => (WarnsAsTheyAppear, WarnsAsSomebodyEnters) = (asTheyAppear, asSomebodyEnters);

    /// <summary>Says whether the target of a blow is told <see cref="BlowAimed"/>, before the game is built. Without it nobody is, and it costs nothing. <c>AddBrain</c> says it for the brains, by the
    /// warnings in its options.</summary>
    /// <param name="isOn">Whether they are.</param>
    public void WarnOfBlows(bool isOn) => WarnsOfBlows = isOn;

    /// <summary>Whether an action goes on and its effect is still to come.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="action">The rule of the action, as in <see cref="BlowAimed"/>.</param>
    [NoAllocation]
    public static bool IsWindingUp(WorldView world, EntityId action)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.TryGetState(action, out AbilityActionState state) && state.Stage == AbilityStage.WindUp;
    }

    /// <summary>Finds all signs that stand now, also those that are away, such as to show them after a load. It looks through every rule of the world, so it is not for each step: ask
    /// for those near a point.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="found">Gets them in place of what it has, as they were told, but with the seconds that are left.</param>
    [NoAllocation]
    public static void FindTelegraphs(WorldView world, List<AbilityTelegraphed> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<EntityId> rules = new();
        world.FindRules<Telegraphed>(rules.List);
        foreach (EntityId rule in rules.List)
        {
            AddTelegraph(world, rule, found);
        }
    }

    /// <summary>Finds the signs near a point, whoever made them, such as to go round them. None that is away is among them.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="point">The point, in world coordinates.</param>
    /// <param name="radius">How far the edge of a sign may be from the point, in metres.</param>
    /// <param name="found">Gets them in place of what it has, the nearest first, as they were told, but with the seconds that are left.</param>
    [NoAllocation]
    public static void FindTelegraphs(WorldView world, Vector3 point, float radius, List<AbilityTelegraphed> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<EntityId> volumes = new();
        using RentedList<EntityId> rules = new();
        world.FindVolumes(point, radius, volumes.List);
        foreach (EntityId volume in volumes.List)
        {
            world.FindRules(volume, rules.List);
            foreach (EntityId rule in rules.List)
            {
                AddTelegraph(world, rule, found);
            }
        }
    }

    /// <summary>Finds the signs in which somebody stands, whoever made them, such as to step out of them. As for an area, the edge of their body is enough.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="who">Who stands there.</param>
    /// <param name="found">Gets them in place of what it has, as they were told, but with the seconds that are left.</param>
    [NoAllocation]
    public static void FindTelegraphs(WorldView world, EntityId who, List<AbilityTelegraphed> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        if (world.IsAway(who) || !world.TryGetPlace(who, out NavigationPlace place))
        {
            return;
        }
        FindTelegraphs(world, place.Position, world.GetReachOf(who), found);
        int kept = 0;
        for (int index = 0; index < found.Count; index++)
        {
            if (world.GetDistanceToVolume(found[index].Sign, who, place.Position) <= 0)
            {
                found[kept++] = found[index];
            }
        }
        found.RemoveRange(kept, found.Count - kept);
    }

    [NoAllocation]
    private static void AddTelegraph(WorldView world, EntityId rule, List<AbilityTelegraphed> found)
    {
        if (world.GetParameters(rule) is Telegraphed sign && world.TryGetState(rule, out TelegraphState state))
        {
            AbilityShot kept = sign.Delayed.Kept;
            found.Add(new(kept.User, kept.MadeBy ?? kept.User, kept.Ability.Id, world.GetOwner(rule), sign.Place, Math.Max(0, state.EndsAt - world.Tick) / (float)world.TicksPerSecond));
        }
    }
}
