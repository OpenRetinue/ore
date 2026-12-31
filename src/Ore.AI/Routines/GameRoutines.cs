// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Routines;

/// <summary>Where people belong at which hour. Make it with <see cref="RoutineRules.AddRoutines"/>.</summary>
public sealed class GameRoutines
{
    private static readonly DefinitionId Away = new("ore:away");
    private static readonly float UsualReach = new KeepNear(0, 1).ContentWithin;

    private readonly Brains _brains;
    private readonly FactNames _names;
    private readonly RoutineOptions _options;

    internal GameRoutines(Brains brains, FactNames names, RoutineOptions options, FactDefinition inPlace, TurnKind turns)
    {
        (_brains, _names, _options, InPlace, Turns) = (brains, names, options, inPlace, turns);
        Stand = new StandInPlaceOperation(inPlace);
    }

    /// <summary>The fact <c>in_place</c> of an actor: whether they stand at the place of the present entry of their <see cref="Routine"/>, fight nobody and carry out no order of others. Only the
    /// routine sets it.</summary>
    public FactDefinition InPlace { get; }

    internal TurnKind Turns { get; }

    internal Operation<StandInPlace, FactSet> Stand { get; }

    /// <summary>Finds the place of the present entry in a routine, or null if the condition of none holds.</summary>
    [NoAllocation]
    internal int? FindPresent(WorldView world, EntityId who, Routine routine)
    {
        IReadOnlyList<RoutineEntry> entries = routine.Entries;
        float hour = _options.Clock.Read(world).Hour;
        int come = 0;
        while (come < entries.Count && entries[come].At <= hour)
        {
            come++;
        }
        for (int back = 1; back <= entries.Count; back++)
        {
            int index = (come - back + entries.Count) % entries.Count;
            if (entries[index].When is not { } when || FactScope.Holds(_names, world, who, when))
            {
                return index;
            }
        }
        return null;
    }

    internal string? FindFault(Routine routine)
    {
        if (routine.Entries.Count == 0)
        {
            return "a routine has at least one entry";
        }
        float before = 0;
        foreach (RoutineEntry entry in routine.Entries)
        {
            string? fault = entry.At is not (>= 0 and < 24) ? "'at' is an hour from 0 to below 24"
                : entry.At < before ? "the entries stand in the order of their hours"
                : entry.Place is null == entry.Thing is null ? "an entry has either a 'place' or a 'thing'"
                : !float.IsFinite(entry.Facing ?? 0) || !float.IsFinite(entry.Place?.Position.LengthSquared() ?? 0) ? "a place and a facing are finite"
                : entry.When is { } when && _names.RolesIn(when).Any(static role => role != FactNames.Owner) ? "'when' reads nobody but the 'owner'"
                : null;
            if (fault is not null)
            {
                return fault;
            }
            before = entry.At;
        }
        return null;
    }

    /// <summary>How somebody stands to the present entry of their routine.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Who.</param>
    /// <param name="rule">The use of the routine.</param>
    [NoAllocation]
    internal RoutineStanding Judge(WorldView world, EntityId who, EntityId rule)
    {
        if (!Brains.TryFind(world, who, out _, out Brain? brain, out _) || !world.TryGetPlace(who, out NavigationPlace own))
        {
            return default;
        }
        using RentedList<EntityId> rules = new();
        world.FindRules(who, rules.List);
        DecisionContext context = new(_brains, world, who, rule, brain, rules.List);
        if (context.Entry is not { } entry)
        {
            return default;
        }
        float reach = ReachOf(brain);
        bool isOrdered = Brains.IsSteered(world, rules.List) || _brains.HasOrderOfOthers(world, who);
        // The brain of a sleeper lets go of nobody before they wake.
        bool isInFight = !world.IsAway(who) && _brains.IsAgainstEnemies(world, who);
        return new(entry, reach)
        {
            Index = context.EntryIndex,
            IsNear = Vector3.Distance(own.Position, entry.Where.Position) <= reach,
            IsOrdered = isOrdered,
            IsInFight = isInFight,
            GoesOn = isInFight && _brains.GoesWhereTheyBelong(world, who),
            IsBusy = !IsUp(world, who) || isOrdered || isInFight,
            IsWalking = world.TryGetWalk(who, out _),
        };
    }

    /// <summary>Whether somebody is neither down nor dead, also if they are away.</summary>
    internal bool IsUp(WorldView world, EntityId who) => _brains.Options.Life.CheckThatItCanAct(world, who) is not { } why || why.Kind == Away;

    // Nearer than that no brain goes.
    private static float ReachOf(Brain brain)
    {
        float? reach = null;
        for (int index = 0; index < brain.Choices.Count; index++)
        {
            if (brain.Choices[index] is KeepNear near)
            {
                reach = Math.Min(reach ?? float.PositiveInfinity, near.ContentWithin);
            }
        }
        return reach ?? UsualReach;
    }

    /// <summary>For how many seconds somebody leaves whom they let go alone.</summary>
    internal float GetIgnoreSeconds(WorldView world, EntityId who) => _brains.Options.GetIgnoreSeconds?.Invoke(world, who) ?? _brains.Options.IgnoreSeconds;

    /// <summary>Whether somebody was made with a level in this step, so that nobody has seen them yet.</summary>
    internal bool IsNewOfLevel(WorldView world, EntityId who) =>
        world.CameInThisStep(who) && world.TryGetName(who, out DefinitionId name) && _options.Levels.Find(name) is not null;

    /// <summary>Whether nothing but the sight of the player keeps somebody from being put to where they belong.</summary>
    [NoAllocation]
    internal static bool CanBePut(WorldView world, EntityId who) =>
        !world.IsHeld(who) && !world.IsAloft(who) && !world.TryGetPlatform(who, out _) && !world.IsTransient(who) && !WorldRegions.IsSource(world, who);

    /// <summary>Whether the player may see somebody at a place.</summary>
    internal bool MayBeSeen(WorldView world, NavigationPlace place) => _options.MayBeSeen(world, place.Position);
}

/// <summary>Whether the player may have seen somebody where they are now.</summary>
internal enum RoutineSight
{
    /// <summary>The game says it.</summary>
    Usual,

    /// <summary>They sleep, or have come back in this step from sleep or from a scene in which the clock has jumped.</summary>
    Hidden,

    /// <summary>They were made with their level or region in this step, so nobody has seen them anywhere.</summary>
    New,
}

/// <param name="Entry">The present entry, or null if they belong to somebody or somewhere else now.</param>
/// <param name="Reach">How near the place they are there, in metres.</param>
internal readonly record struct RoutineStanding(RoutineEntry? Entry, float Reach)
{
    /// <summary>The place of the entry in the routine.</summary>
    public int? Index { get; init; }

    public bool IsNear { get; init; }

    /// <summary>Whether they carry out an order of others.</summary>
    public bool IsOrdered { get; init; }

    public bool IsInFight { get; init; }

    /// <summary>Whether they go on to their place, though they have not let go of whom they fought.</summary>
    public bool GoesOn { get; init; }

    /// <summary>Whether they are down or dead, fight or carry out an order of others.</summary>
    public bool IsBusy { get; init; }

    public bool IsWalking { get; init; }

    public bool IsInPlace => Entry is not null && IsNear && !IsBusy && !IsWalking;
}
