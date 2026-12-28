// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

// What a world of regions keeps in a save, on the things themselves and on the world. It is written when the world is saved.
internal sealed class RegionStates
{
    private readonly RuleSchemaBuilder _rules;

    public RegionStates(GameSetup setup)
    {
        _rules = setup.Rules;
        StateSchemaBuilder states = setup.Rules.States;
        Asleep = states.AddFlag("regions:asleep");
        Source = states.AddFlag("regions:source");
        Departure = states.AddState("regions:departure", 1, RegionForms.Default.SavedDeparture);
        Gone = states.AddList("regions:gone", 1, RegionForms.Default.DefinitionId);
        Lost = states.AddList("regions:lost", 1, RegionForms.Default.DefinitionId);
        Changed = states.AddList("regions:changed", 1, RegionForms.Default.SavedChange);
        Left = states.AddList("regions:left", 1, RegionForms.Default.SavedLeft);
        Freed = states.AddList("regions:freed", 1, RegionForms.Default.DefinitionId);
        FreeFromLevels = new(Freed);
        SendHome = new(Freed);
        Loaded = states.AddList("regions:loaded", 1, RegionForms.Default.SavedRegion);
        Asked = states.AddList("regions:asked", 1, RegionForms.Default.SavedAsked);
        Places = states.AddList("regions:places", 1, RegionForms.Default.SavedPlace);
        Fights = states.AddList("regions:fights", 1, RegionForms.Default.SavedFight);
        In = states.AddState("regions:in", 1, RegionForms.Default.SavedIn);
        Followed = states.AddFlag("regions:followed");
        setup.Rules.AddToSave("regions", RegionForms.Default.RegionRecords, WorldRegions.TakeRecords, (world, records) => WorldRegions.GiveRecords(world, this, records with
        {
            Gone = WithCurrentIds(records.Gone, static name => name, static (_, id) => id),
            Changed = WithCurrentIds(records.Changed, static change => change.Name, static (change, id) => change with { Name = id }),
            Freed = WithCurrentIds(records.Freed, static name => name, static (_, id) => id),
            Lost = WithCurrentIds(records.Lost ?? [], static name => name, static (_, id) => id),
        }));
        setup.Rules.AddSaveCheck(WorldRegions.CheckSaveOf);
        setup.Rules.AddOperation("regions:take-down", TakeDown);
        setup.Rules.AddOperation("regions:keep-taken-down", KeepTakenDown);
        setup.Rules.AddOperation("regions:drop-left", DropLeft);
        setup.Rules.AddOperation("regions:draw-respawn", DrawRespawn);
        setup.Rules.AddOperation(FreeFromLevelsOperation.Name, FreeFromLevels);
        setup.Rules.AddOperation("regions:send-home", SendHome);

        IReadOnlyList<T> WithCurrentIds<T>(IReadOnlyList<T> entries, Func<T, DefinitionId> idOf, Func<T, DefinitionId, T> withId) => setup.PlacedThings?.WithCurrentIds(entries, idOf, withId) ?? entries;
    }

    /// <summary>The life of the game, or null if nothing has any. It may be added after the regions.</summary>
    public Life? Life => _rules.Life;

    public FlagKind Asleep { get; }

    public FlagKind Source { get; }

    public StateKind<SavedDeparture> Departure { get; }

    public ListKind<DefinitionId> Gone { get; }

    /// <summary>Of those that are gone, the names of what could have come again and was not drawn.</summary>
    public ListKind<DefinitionId> Lost { get; }

    /// <summary>What changed of the placed things that are not in the world now, by their names.</summary>
    public ListKind<SavedChange> Changed { get; }

    /// <summary>What no level places and is not in the world now, in the order in which it was left.</summary>
    public ListKind<SavedLeft> Left { get; }

    /// <summary>The names of those who belong to no level any more, in their order.</summary>
    public ListKind<DefinitionId> Freed { get; }

    public ListKind<SavedRegion> Loaded { get; }

    /// <summary>The regions for which the game was asked what it adds, in this order.</summary>
    public ListKind<SavedAsked> Asked { get; }

    public ListKind<SavedPlace> Places { get; }

    /// <summary>Of somebody, whom they fought last and when.</summary>
    public ListKind<SavedFight> Fights { get; }

    /// <summary>The region that somebody is in.</summary>
    public StateKind<SavedIn> In { get; }

    /// <summary>Somebody whose region the game asks for, without that they are a source.</summary>
    public FlagKind Followed { get; }

    public TakeDownOperation TakeDown { get; } = new();

    public KeepTakenDownOperation KeepTakenDown { get; } = new();

    public DrawRespawnOperation DrawRespawn { get; } = new();

    public FreeFromLevelsOperation FreeFromLevels { get; }

    public SendHomeOperation SendHome { get; }

    public TellOperation<LeftThingDropped> DropLeft { get; } = new(static dropped => dropped.Other);
}

internal readonly record struct SavedDeparture(double At, DepartureReason Reason);

/// <param name="Name">The name of the region.</param>
/// <param name="BeyondSince">Since when it has been beyond reach, in seconds of the world, or null while it is kept.</param>
/// <param name="IsBeingMade">Whether something that is placed there is still to be made.</param>
internal readonly record struct SavedRegion(string Name, double? BeyondSince, bool IsBeingMade);

internal readonly record struct SavedFight(WeakId Other, double At);

/// <param name="Name">The name of the source.</param>
/// <param name="At">Where it is.</param>
/// <param name="Region">The region that it lies in, or null if it is not known.</param>
internal readonly record struct SavedPlace(string Name, Vector3 At, string? Region = null);

internal readonly record struct SavedIn(string Region);

internal readonly record struct SavedAsked(string Region);

[JsonSourceGenerationOptions(Converters = [typeof(Vector3JsonConverter)])]
[JsonSerializable(typeof(DefinitionId))]
[JsonSerializable(typeof(SavedChange))]
[JsonSerializable(typeof(SavedLeft))]
[JsonSerializable(typeof(SavedDeparture))]
[JsonSerializable(typeof(SavedRegion))]
[JsonSerializable(typeof(SavedFight))]
[JsonSerializable(typeof(SavedPlace))]
[JsonSerializable(typeof(SavedIn))]
[JsonSerializable(typeof(SavedAsked))]
[JsonSerializable(typeof(RegionRecords))]
internal sealed partial class RegionForms : JsonSerializerContext;
