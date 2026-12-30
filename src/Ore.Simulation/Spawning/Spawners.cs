// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Things.Timing;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Spawning;

/// <summary>Reads and calls the spawners of a world, from <see cref="SpawnerRules.AddSpawners"/>.</summary>
public sealed class Spawners
{
    private readonly StateKind<SpawnMaker> _maker;
    private readonly StartSpawnerOperation _start;
    private readonly EntityDefinitions _entities;

    internal Spawners(StateKind<SpawnMaker> maker, StateKind<DueTurn> due, EntityDefinitions entities)
    {
        _maker = maker;
        _entities = entities;
        _start = new StartSpawnerOperation(due);
    }

    /// <summary>Lets a spawner create some now.</summary>
    public Operation<SpawnFrom, SpawnFrom> SpawnFrom { get; } = new SpawnFromOperation();

    /// <summary>Starts a spawner and keeps who did it.</summary>
    public Operation<StartSpawner, StartSpawner> Start => _start;

    /// <summary>Does what was asked for while the spawner was away.</summary>
    /// <returns>Whether that was a start by somebody.</returns>
    internal bool DoWhatIsDue(RuleContext rule) => _start.DoWhatIsDue(rule);

    /// <summary>How far a spawner is, if it is one.</summary>
    public static bool TryGet(WorldView world, EntityId spawner, out SpawnerStatus status)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.TryFindRule(spawner, out EntityId rule, out Spawner? parameters) || !world.TryGetState(rule, out SpawnerState state))
        {
            status = default;
            return false;
        }
        int alive = state.CountWith(CountAlive(world, rule));
        int canMake = state.IsDead ? 0 : Math.Max(0, CountFree(world, spawner, rule, parameters, state, alive) - state.Owed);
        status = new(alive, state.Made, state.Wave, parameters.WaveAt(state.Wave).InAll, state.MakesMore(parameters), canMake);
        return true;
    }

    /// <summary>How many a spawner of a level has made and still has that is not in the world and is made when somebody comes near, or nothing if it was not there yet.</summary>
    internal static (int Alive, int Made) FindKept(WorldView world, DefinitionId spawner)
    {
        if (!WorldRegions.TryFindKept(world, spawner, out EntityRecord? kept)
            || kept?.Rules.FirstOrDefault(static rule => rule is { Name: SpawnerRule.Name, HasEnded: false }) is not { } rule
            || rule.States.GetValueOrDefault(SpawnerRule.Name) is not { Value.ValueKind: JsonValueKind.Object } value)
        {
            return default;
        }
        SpawnerState state = value.Value.Deserialize(SpawnForms.Default.SpawnerState);
        return (state.CountWith(0), state.Made);
    }

    /// <summary>Who created somebody, also once they do not count as its own any more.</summary>
    /// <returns>Whether a spawner did.</returns>
    public bool TryGetMaker(WorldView world, EntityId who, out SpawnMaker maker)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.TryGet(who, _maker, out maker);
    }

    /// <summary>Finds a spawner's own, also those that are away, in the order in which they were created.</summary>
    /// <param name="world">The world.</param>
    /// <param name="spawner">The spawner.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    [NoAllocation]
    public static void FindAlive(WorldView world, EntityId spawner, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        if (world.TryFindRule(spawner, out EntityId rule, out Spawner? _))
        {
            AddAlive(world, rule, found);
        }
    }

    /// <summary>Whether something that has slept for long may be removed. A spawner may not, since it would begin anew and not know its own.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="who">What sleeps.</param>
    internal bool MayLetGo(WorldView world, EntityId who) => !IsSpawner(world, who) && (!IsOfSpawner(world, who) || TryFindOwn(world, who, out _, out _, out _));

    /// <summary>Gives one of a spawner's own back to it right before the regions remove them: they are among those who return, so the spawner makes them again once it is
    /// awake, and nothing takes them for killed. Whoever was killed earlier in the same step is not its own any more.</summary>
    /// <param name="world">The world, as the removal lands.</param>
    /// <param name="who">What the regions remove.</param>
    internal void GiveBack(World world, EntityId who)
    {
        if (TryFindOwn(world.View, who, out EntityId spawner, out SpawnerState state, out EntityDefinition? what))
        {
            world.SetRuleState(spawner, state with { Alive = state.Alive - 1, Returning = [.. state.Returning ?? [], ReturningAs(world.View, who, what)] });
        }
    }

    private bool TryFindOwn(WorldView world, EntityId who, out EntityId spawner, out SpawnerState state, [NotNullWhen(true)] out EntityDefinition? what)
    {
        (spawner, state, what) = (default, default, null);
        if (FindSpawned(world, who) is not { } own)
        {
            return false;
        }
        spawner = world.GetAttachedBy(own);
        return world.Exists(spawner) && world.GetParameters(spawner) is Spawner && world.TryGetState(spawner, out state) && _entities.TryGet(world, who, out what);
    }

    /// <summary>Whether a spawner in a volume, or the volume itself as a spawner, still has to make some of its own again that the regions have removed or that a save had.
    /// They live, so the volume is not empty for good while nobody is in it.</summary>
    /// <param name="world">The world.</param>
    /// <param name="volume">The volume.</param>
    [NoAllocation]
    public static bool AreAnyToReturn(WorldView world, EntityId volume)
    {
        ArgumentNullException.ThrowIfNull(world);
        Volume within = world.GetVolume(volume);
        using RentedList<EntityId> spawners = new();
        world.FindRules<Spawner>(spawners.List);
        foreach (EntityId rule in spawners.List)
        {
            if (!world.TryGetState(rule, out SpawnerState state) || state.Returning is null || world.GetParameters(rule) is not Spawner spawner)
            {
                continue;
            }
            EntityId owner = world.GetOwner(rule);
            if (owner == volume || (spawner.At.Count == 0 && IsIn(owner)))
            {
                return true;
            }
            for (int index = 0; index < spawner.At.Count; index++)
            {
                if (world.TryFind(spawner.At[index].Id, out EntityId at) && IsIn(at))
                {
                    return true;
                }
            }
        }
        return false;

        bool IsIn(EntityId place) =>
            place == volume || (world.TryGetPlace(place, out NavigationPlace stands) ? within.Shape.Contains(within.Position, stands.Position)
                : world.IsVolume(place) && within.Shape.Contains(within.Position, world.GetVolume(place).Position));
    }

    /// <summary>Whether something was made by a spawner that is still there.</summary>
    internal static bool IsOfSpawner(WorldView world, EntityId who) => FindSpawned(world, who) is { } own && world.Exists(world.GetAttachedBy(own));

    internal static bool IsSpawner(WorldView world, EntityId who) => world.FindParameters<Spawner>(who) is not null;

    /// <summary>The rule that makes somebody one of a spawner's own, or null.</summary>
    internal static EntityId? FindSpawned(WorldView world, EntityId who) => world.TryFindRule(who, out EntityId rule, out Spawned? _) ? rule : null;

    internal StateValue MakerOf(EntityId spawner, int number, int wave, WeakId startedBy) => _maker.WithValue(new(new(spawner), number, wave, startedBy));

    internal ReturningOne ReturningAs(WorldView world, EntityId who, EntityDefinition what)
    {
        SpawnMaker maker = world.Get(who, _maker);
        return new(what.Id, maker.Number, maker.Wave);
    }

    /// <summary>Adds the own of a spawner to a list, in the order in which they were created.</summary>
    [NoAllocation]
    internal static void AddAlive(WorldView world, EntityId spawner, List<EntityId> found)
    {
        using RentedList<EntityId> rules = new();
        world.FindRulesAttachedBy(spawner, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is Spawned)
            {
                found.Add(world.GetOwner(rule));
            }
        }
    }

    [NoAllocation]
    internal static int CountAlive(WorldView world, EntityId spawner)
    {
        using RentedList<EntityId> alive = new();
        AddAlive(world, spawner, alive.List);
        return alive.List.Count;
    }

    /// <summary>How many it may still create, with those that it owes.</summary>
    [NoAllocation]
    internal static int CountFree(WorldView world, EntityId owner, EntityId spawner, Spawner parameters, in SpawnerState state, int alive)
    {
        SpawnWave wave = parameters.WaveAt(state.Wave);
        int free = wave.InAll - state.MadeInWave ?? int.MaxValue;
        if (wave.Alive is { } most)
        {
            using RentedList<EntityId> rules = new();
            world.FindRules(owner, rules.List);
            int lost = 0;
            foreach (EntityId rule in rules.List)
            {
                lost += world.GetParameters(rule) is SpawnLoss && world.GetAttachedBy(rule) == spawner ? 1 : 0;
            }
            free = Math.Min(free, most - alive - lost);
        }
        return free;
    }
}
