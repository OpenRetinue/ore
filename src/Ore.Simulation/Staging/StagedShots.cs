// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>A shot whose end a scene has decided, as it is now.</summary>
/// <param name="Id">The same as long as it flies.</param>
/// <param name="What">What flies.</param>
/// <param name="Position">Where it is, in world coordinates.</param>
/// <param name="Velocity">How it flies, in metres per second.</param>
public readonly record struct StagedShotInFlight(EntityId Id, DefinitionId What, Vector3 Position, Vector3 Velocity);

/// <summary>Finds the shots whose end a scene has decided, for a host that shows them.</summary>
public static class StagedShots
{
    /// <summary>Finds all that fly now, in the order in which they left.</summary>
    /// <param name="world">The world.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public static void Find(WorldView world, List<StagedShotInFlight> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<EntityId> rules = new();
        world.FindRules(world.Entity, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is not StagedShot shot || !world.TryGetState(rule, out StagedShotState state))
            {
                continue;
            }
            float seconds = (float)(world.GetSecondsOfTimer(rule, state.Past is not null ? StagedShotTimer.Gone : StagedShotTimer.Counts) ?? 0);
            if (state.Past is { } past)
            {
                found.Add(new(rule, shot.What.Id, StagedFlight.GetPoint(past.From, past.To, past.Seconds, past.Gravity, seconds), StagedFlight.GetVelocity(past.From, past.To, past.Seconds, past.Gravity, seconds)));
                continue;
            }
            (StagedShot way, Vector3 from) = FindWay(shot, state);
            Vector3 end = FindEnd(world, way, from, state.Aim);
            found.Add(new(rule, shot.What.Id, StagedFlight.GetPoint(from, end, way.Seconds, way.What.Definition.Projectile!.Gravity, seconds), GetVelocity(way, from, end, seconds)));
        }
    }

    /// <summary>On which way it is now, there or back, and from where that began.</summary>
    internal static (StagedShot Way, Vector3 From) FindWay(StagedShot shot, in StagedShotState state) => state.Turned is { } turned ? (shot.Back!, turned) : (shot, shot.From);

    /// <summary>Where it is to end, which moves with the target.</summary>
    internal static Vector3 FindEnd(WorldView world, StagedShot shot, Vector3 from, Vector3 otherwise) =>
        StagedAim.TryFind(world, shot.Blow, from, shot.What.Definition.Projectile!.Radius, out Vector3 end) ? end : otherwise;

    internal static Vector3 GetVelocity(StagedShot shot, Vector3 from, Vector3 end, float seconds)
    {
        EntityProjectile flight = shot.What.Definition.Projectile!;
        Vector3 way = end - from;
        return shot.Seconds > 0 ? StagedFlight.GetVelocity(from, end, shot.Seconds, flight.Gravity, seconds)
            : way.LengthSquared() > 0 ? Vector3.Normalize(way) * flight.Speed : default;
    }
}
