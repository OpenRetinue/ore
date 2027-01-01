// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Things.Moving;

/// <summary>Works out where platforms are, from the level and the state of their mechanisms.</summary>
internal sealed class Platforms(Func<Levels?> getLevels)
{
    // Those of doors lie between 2^63 and here.
    private const ulong FirstKey = 3UL << 62;

    // In the solid ground, all keys from 2^63 on are those of volumes that close the way.
    private const ulong FirstDeck = 1UL << 62;

    private const ulong FirstObstacle = 1UL << 63;

    private readonly Func<Levels?> _getLevels = getLevels;

    public static ulong KeyOf(DefinitionId thing, string position) =>
        StableHash.Add(StableHash.Add(StableHash.Of(thing.Value), "/"), position) | FirstKey;

    // No position of a mechanism is blank.
    public static ulong KeyOfFloor(DefinitionId thing) => KeyOf(thing, "");

    public static ulong KeyOfObstacle(string name) => (StableHash.Of(name) & (FirstDeck - 1)) | FirstObstacle;

    public static ulong KeyOfDeck(DefinitionId thing) => (StableHash.Of(thing.Value) & (FirstDeck - 1)) | FirstDeck;

    public static Volume GetVolume(PlacedThing thing, PlatformStop stop) => GetVolume(thing, stop.At ?? thing.At);

    private static Volume GetVolume(PlacedThing thing, Vector3 at) => (thing.Volume ?? thing.What!.Definition.Volume)!.Value.At(at, thing.Facing);

    /// <summary>Where the solid ground of a platform that carries nobody is, in the frame of the thing. This follows from its mechanism, so nothing keeps it.</summary>
    public static SolidPiece GetPieceWithoutDeck(PlacedThing thing, Platform parameters, in MechanismStatus status)
    {
        Vector3 from = parameters.StopAt(status.From).At ?? thing.At;
        Vector3 to = parameters.StopAt(status.To).At ?? thing.At;
        return new(KeyOfDeck(thing.Id), status.IsMoving ? Vector3.Lerp(from, to, parameters.EasingOf(status.From, status.To).Ease(status.Fraction)) : to, TurnOf(thing));
    }

    private static Quaternion TurnOf(PlacedThing thing) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, thing.Facing);

    /// <summary>Where the deck is, in the frame of the thing.</summary>
    public SolidPiece? GetDeck(WorldView world, EntityId platform) => FindThing(world, platform) is not { } thing ? null
        : new(KeyOfDeck(thing.Id), world.GetVolume(platform).Position - GetVolume(thing, Vector3.Zero).Position, TurnOf(thing));

    /// <summary>What a level places, if it is a volume.</summary>
    public PlacedThing? FindThing(WorldView world, EntityId platform) => FindPlaced(world, platform) is { IsVolume: true } thing ? thing : null;

    public PlacedThing? FindPlaced(WorldView world, EntityId platform) =>
        world.TryGetName(platform, out DefinitionId name) ? _getLevels()?.Find(name) : null;

    /// <summary>Where the middle of its volume is while it stands in a position.</summary>
    public Vector3 GetPlace(WorldView world, EntityId platform, Platform parameters, string position) =>
        GetVolume(FindThing(world, platform) ?? throw new InvalidOperationException("A platform is a thing of a level."), parameters.StopAt(position)).Position;

    /// <summary>The stops of others at the place of a stop.</summary>
    public IReadOnlyList<SharedStop> FindSharing(WorldView world, EntityId platform, string position) =>
        _getLevels() is { SharedStops: { Count: > 0 } shared } && world.TryGetName(platform, out DefinitionId name) && shared.TryGetValue((name, position), out SharedStop[]? others) ? others : [];

    /// <summary>Whether another platform is where it would come to stand, is on its way there or has not left it completely, or somebody who is not on the platform is there.</summary>
    public bool IsGoalTaken(WorldView world, EntityId thing, string position, Mechanisms mechanisms)
    {
        if (world.FindParameters<Platform>(thing) is not { Carries: true } platform)
        {
            return false;
        }
        IReadOnlyList<SharedStop> others = FindSharing(world, thing, position);
        for (int index = 0; index < others.Count; index++)
        {
            if (IsTakenBy(world, others[index], mechanisms))
            {
                return true;
            }
        }
        using RentedList<EntityId> there = new();
        using RentedList<EntityId> aboard = new();
        world.FindInTheWay(thing, GetPlace(world, thing, platform, position), there.List);
        world.FindInTheWay(thing, aboard.List);
        foreach (EntityId body in there.List)
        {
            if (!aboard.List.Contains(body))
            {
                return true;
            }
        }
        return false;
    }

    private bool IsTakenBy(WorldView world, in SharedStop stop, Mechanisms mechanisms)
    {
        if (!world.TryFind(stop.Thing, out EntityId other))
        {
            return WorldRegions.TryFindPlaceKept(world, stop.Thing, out _) && mechanisms.FindKept(world, stop.Thing, stop.Mechanism) is { } kept
                && stop.Mechanism.Positions[kept.To] == stop.Position;
        }
        return !world.IsDead(other) && world.FindParameters<Platform>(other) is { Carries: true } platform && mechanisms.TryGet(world, other, out MechanismStatus status)
            && (status.To == stop.Position || (status.From == stop.Position && world.GetVolume(other).Position != GetPlace(world, other, platform, status.To)));
    }
}

/// <summary>A stop of a platform at whose place another one has a stop too.</summary>
/// <param name="Thing">The platform.</param>
/// <param name="Mechanism">What its level gives it.</param>
/// <param name="Position">The position of its mechanism.</param>
internal readonly record struct SharedStop(DefinitionId Thing, Mechanism Mechanism, string Position);
