// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Loot;
using Ore.Simulation.Orders;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Things.Timing;

namespace Ore.Simulation.Spawning;

internal sealed class SpawnerRule(SpawnerOptions options, Spawners spawners, SpawnerRule.Tells tells, Func<TurnCycleOperation?> getTurn)
    : Rule<Spawner, SpawnerState>, IReactTo<Attached>, IReactTo<TurnCycle>, IReactTo<StartSpawner>, IReactTo<SpawnFrom>, IReactTo<StartedRuleEnded>,
        IReactTo<Died>, IReactTo<Ended>, IReactTo<Awoke>, IReactToTimer<SpawnerRule.Clock>
{
    internal const string Name = "entities:spawner";

    private const float SecondsBetweenTries = 1;

    private readonly SpawnerOptions _options = options;
    private readonly Spawners _spawners = spawners;
    private readonly Tells _tells = tells;
    private readonly Func<TurnCycleOperation?> _getTurn = getTurn;

    internal enum Clock
    {
        Turn,
        Wave,
        Try,
        Beat,
        Respawn,
    }

    // Text only for a fault in what the game asks for.
    [IgnoreAllocation]
    private static string Missing(string member, string option) => $"'{member}' needs {nameof(SpawnerOptions)}.{option}, which the game has not given.";

    internal sealed record Tells(
        TellOperation<SpawnPlaced> Placed, TellOperation<SpawnedOne> Spawned, TellOperation<WaveBegan> Wave, TellOperation<SpawnerCleared> Cleared);

    protected internal override string? FindFault(Spawner parameters) => parameters switch
    {
        { ChildrenDie: true } when _options.Life is null => Missing("childrenDie", nameof(SpawnerOptions.Life)),
        { WaitsWhileNear: > 0 } when _options.CountsAsNear is null => Missing("waitsWhileNear", nameof(SpawnerOptions.CountsAsNear)),
        _ => FindShot(parameters) ?? FindNowhere(parameters) ?? FindFaultOfTables(parameters),
    };

    // Nobody has died when it draws. Asked when content loads and when a spawner is attached, and not in a step that repeats.
    [IgnoreAllocation]
    private string? FindFaultOfTables(Spawner parameters) =>
        (parameters.Waves?.Select(static wave => wave.Table) ?? [parameters.Table]).OfType<DefinitionReference<LootTable<EntityDefinition>>>()
            .Select(table => _options.Entities.FindKillerIn(table.Definition) ?? EntityDefinitions.FindGivenInVain(table.Definition)).FirstOrDefault(static fault => fault is not null);

    private static string? FindNowhere(Spawner parameters) =>
        parameters.At.Select(static at => at.Definition).FirstOrDefault(static thing => !thing.IsVolume && thing.What?.Definition.Body is null) is { } nowhere
            ? Nowhere(nowhere.Id)
            : null;

    private static string? FindShot(Spawner parameters) =>
        (parameters.Waves?.Select(static wave => wave.What) ?? [parameters.What]).FirstOrDefault(static what => what?.Definition.Projectile is not null) is { } shot
            ? Shot(shot.Id)
            : null;

    // Text only for a fault in what the game asks for.
    [IgnoreAllocation]
    private static string Nowhere(DefinitionId id) => $"'{id}' has neither a body nor a volume, so nothing can appear at it.";

    // Text only for a fault in what the game asks for.
    [IgnoreAllocation]
    private static string Shot(DefinitionId id) => $"'{id}' is shot, so it cannot be spawned.";

    protected internal override Lifetime? GetLifetime(Spawner parameters) => Lifetime.UntilRemoved;

    protected internal override bool IsLasting(Spawner parameters) => true;

    // Those of its own that live are made again, each as what it is. A loss that it has not noticed yet is still one.
    [IgnoreAllocation]
    protected internal override SpawnerState GetLasting(WorldView world, EntityId rule, in SpawnerState state)
    {
        using RentedList<EntityId> alive = new();
        Spawners.AddAlive(world, rule, alive.List);
        ImmutableArray<ReturningOne>.Builder returning = ImmutableArray.CreateBuilder<ReturningOne>();
        returning.AddRange(state.Returning ?? []);
        foreach (EntityId who in alive.List)
        {
            if (_options.Entities.TryGet(world, who, out EntityDefinition? what))
            {
                returning.Add(_spawners.ReturningAs(world, who, what));
            }
        }
        return state with { Alive = Math.Max(0, state.Alive - alive.List.Count), StartedBy = default, Returning = returning.Count == 0 ? null : returning.ToImmutable() };
    }

    // It hears the end of its last one after its own death.
    protected internal override SleepReasons GetStaysAwakeWhile(Spawner parameters) => SleepReasons.OwnerDead;

    protected internal override StackId? GetStack(Spawner parameters) => new(Name);

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Spawner> arriving) =>
        StackAnswer.KeepPresent(Refusal.Mistake("it is a spawner already"));

    public void React(RuleContext rule, in Attached happened)
    {
        if (!Parameters(rule).StartsOff)
        {
            // The other things of its level may not be there yet.
            Start(rule, Wait(rule, State(rule), 0));
        }
    }

    public void React(RuleContext rule, in TurnCycle happened)
    {
        if (happened.IsOn)
        {
            Start(rule, State(rule));
        }
        else if (State(rule) is { IsRunning: true } or { Owed: > 0 })
        {
            Look(rule, State(rule) with { IsRunning = false, Owed = 0 });
        }
    }

    public void React(RuleContext rule, in Awoke happened)
    {
        SpawnerState state = State(rule);
        // Those of its own may be still to return, or one was lost shortly before the save and not noticed yet. It looks first, since what is due may not be read once it is asked for.
        if ((!state.IsBlocked && (state.HasBegun || state.Returning is not null)) || HasDied(rule, state))
        {
            Look(rule, state);
        }
        if (!_spawners.DoWhatIsDue(rule))
        {
            _getTurn()?.DoWhatIsDue(rule);
        }
    }

    public void React(RuleContext rule, in StartSpawner happened) => Start(rule, State(rule) with { StartedBy = new(happened.By) });

    public void React(RuleContext rule, in SpawnFrom happened) => Look(rule, State(rule) with { Owed = State(rule).Owed + happened.Count });

    public void React(RuleContext rule, in StartedRuleEnded happened) => Look(rule, State(rule));

    public void React(RuleContext rule, in Died happened) => Look(rule, State(rule));

    // Nobody tells it of its death while it sleeps.
    private bool HasDied(RuleContext rule, in SpawnerState state) => !state.IsDead && _options.Life?.IsDead(rule.World, rule.Owner) == true;

    public void React(RuleContext rule, in Ended happened)
    {
        if (Parameters(rule).ChildrenDie)
        {
            EndChildren(rule);
        }
        else if (Spawners.CountAlive(rule.World, rule.Id) is > 0 and int left)
        {
            string text = GoneWhileLeft(rule.World, rule.Owner, left);
            // Content that takes it out of the world itself means that.
            if (rule.World.FindParameters<Remove>(rule.Owner) is not null)
            {
                rule.Inform(text);
            }
            else
            {
                rule.Warn(text);
            }
        }
    }

    // Text only for the warning that it gives.
    [IgnoreAllocation]
    private static string GoneWhileLeft(WorldView world, EntityId owner, int left)
    {
        string name = world.TryGetName(owner, out DefinitionId id) ? $"'{id}'" : $"{owner}";
        return $"The spawner {name} is gone while {left} of its own are left, so nothing tells when it is cleared.";
    }

    public void ReactToTimer(RuleContext rule, Clock timer, int times)
    {
        SpawnerState state = State(rule);
        if (timer == Clock.Turn)
        {
            StartBeat(rule, Parameters(rule).WaveAt(state.Wave));
        }
        Look(rule, timer switch
        {
            Clock.Turn or Clock.Beat => state with { IsReady = true },
            Clock.Wave => state with { IsLate = true },
            Clock.Respawn => state.IsDead ? state : BeginAnew(rule, state),
            _ => state with { IsBlocked = false },
        });
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static SpawnLoss LossOf(float seconds) => new(seconds);

    // Once, when the spawner ends.
    [IgnoreAllocation]
    private void EndChildren(RuleContext rule)
    {
        using RentedList<EntityId> children = new();
        Spawners.AddAlive(rule.World, rule.Id, children.List);
        foreach (EntityId child in children.List)
        {
            EndChild(rule, child);
        }
    }

    // Once for each, when the spawner ends.
    [IgnoreAllocation]
    private void EndChild(RuleContext rule, EntityId child)
    {
        if (rule.World.Has(child, _options.Life!))
        {
            rule.Request(_options.Life!.Kill, new Kill(child)).IfRefused((after, _) => after.Remove(child));
        }
        else
        {
            rule.Remove(child);
        }
    }

    private void Start(RuleContext rule, SpawnerState state)
    {
        bool begins = !state.HasBegun && !state.IsDead;
        bool wasRunning = state.IsRunning;
        state = state with { IsRunning = true, HasBegun = true };
        SpawnWave wave = Parameters(rule).WaveAt(state.Wave);
        Look(rule, begins ? Begin(rule, state) : wave.KeepsBeat && !wasRunning ? BeginTurns(rule, wave, state) : state);
    }

    private static SpawnerState BeginTurns(RuleContext rule, SpawnWave wave, in SpawnerState state)
    {
        rule.StopTimer(Clock.Turn);
        rule.StopTimer(Clock.Beat);
        if (wave.StartsAfter > 0)
        {
            rule.StartTimer(Clock.Turn, wave.StartsAfter, countsWhileAsleep: true);
            return state with { IsReady = false };
        }
        StartBeat(rule, wave);
        return state with { IsReady = true };
    }

    // Apart from the turns themselves, so that it goes on whatever they do.
    private static void StartBeat(RuleContext rule, SpawnWave wave)
    {
        if (wave.KeepsBeat)
        {
            rule.StartTimer(Clock.Beat, wave.Every, repeat: true, countsWhileAsleep: true);
        }
    }

    private SpawnerState Begin(RuleContext rule, in SpawnerState state)
    {
        Spawner spawner = Parameters(rule);
        SpawnWave wave = spawner.WaveAt(state.Wave);
        rule.StopTimer(Clock.Wave);
        if (wave.NextAfter is { } seconds && state.Wave < spawner.WaveCount - 1)
        {
            rule.StartTimer(Clock.Wave, seconds, countsWhileAsleep: true);
        }
        rule.Request(_tells.Wave, new WaveBegan(rule.Owner, state.Wave));
        return BeginTurns(rule, wave, state with { IsLate = false });
    }

    // Those that are left count for the first wave, so that it makes what is missing. One that is stopped begins with its next start.
    private SpawnerState BeginAnew(RuleContext rule, in SpawnerState state)
    {
        SpawnerState anew = state with { Wave = 0, MadeInWave = state.CountWith(Spawners.CountAlive(rule.World, rule.Id)), Owed = 0, HasBegun = state.IsRunning };
        return state.IsRunning ? Begin(rule, anew) : anew;
    }

    // Everything that happens ends here: it counts its own, and then does what is due.
    private void Look(RuleContext rule, SpawnerState state)
    {
        Spawner spawner = Parameters(rule);
        SpawnWave wave = spawner.WaveAt(state.Wave);
        if (HasDied(rule, state))
        {
            if (spawner.ChildrenDie)
            {
                EndChildren(rule);
            }
            state = state with { IsDead = true, Owed = 0, Returning = spawner.ChildrenDie ? null : state.Returning };
        }
        // What it missed while it was away is told before that it was stopped.
        if (_getTurn()?.IsStopDue(rule.World, rule.Owner) == true)
        {
            state = state with { IsRunning = false, Owed = 0 };
        }
        // One that was created counts once it has its place, also if it is there before.
        int lost = Math.Max(0, state.Alive - Spawners.CountAlive(rule.World, rule.Id));
        state = state with { Alive = state.Alive - lost };
        if (lost > 0 && !state.IsDead && spawner.RespawnsAfter is { } seconds)
        {
            rule.StartTimer(Clock.Respawn, seconds, countsWhileAsleep: true);
        }
        float replacesAfter = wave.ReplacesAfter ?? wave.Every;
        if (lost > 0 && wave.Alive is not null && replacesAfter > 0 && !wave.KeepsBeat && !state.IsDead)
        {
            for (int index = 0; index < lost; index++)
            {
                rule.Attach(rule.Owner, LossOf(replacesAfter), Lasts.WithRule);
            }
            // They count from the next step on.
            state = Wait(rule, state, 0);
        }
        // In the step in which one was created it waits, so that this one is told before the next wave.
        if (state.MakesMore(spawner) && state.Wave < spawner.WaveCount - 1
            && (state.IsLate || (!state.IsBlocked && state.MadeInWave >= wave.InAll && state is { Owed: 0, Returning: null } && state.Alive <= wave.NextAtLeft)))
        {
            state = Begin(rule, state with { Wave = state.Wave + 1, MadeInWave = 0, Owed = 0 });
            wave = spawner.WaveAt(state.Wave);
        }
        if (state is { IsReady: true, IsBlocked: false, Owed: 0 } && state.MakesMore(spawner))
        {
            int turn = Math.Min(
                wave.AtOnce ?? (wave.Every > 0 ? 1 : int.MaxValue),
                Spawners.CountFree(rule.World, rule.Owner, rule.Id, spawner, state, state.CountWith(state.Alive)));
            if (turn > 0 || wave.KeepsBeat)
            {
                state = state with { IsReady = false, Owed = Math.Max(0, turn) };
            }
            if (turn > 0 && !wave.KeepsBeat)
            {
                rule.StartTimer(Clock.Turn, wave.Every, countsWhileAsleep: true);
            }
        }
        if (!state.MakesMore(spawner))
        {
            rule.StopTimer(Clock.Beat);
        }
        bool isCleared = state is { Alive: 0, Owed: 0, Returning: null } && !state.MakesMore(spawner);
        if (isCleared && !state.WasCleared)
        {
            rule.Request(_tells.Cleared, new SpawnerCleared(rule.Owner));
        }
        state = state with { WasCleared = isCleared };
        if (!state.IsBlocked && (state.Owed > 0 || state.Returning is not null))
        {
            Create(rule, spawner, wave, state);
        }
        else
        {
            SetState(rule, state);
        }
    }

    // One in each step, so that it knows of each whether it has a place before it counts the next.
    // Once for each entity that appears.
    [IgnoreAllocation]
    private void Create(RuleContext rule, Spawner spawner, SpawnWave wave, SpawnerState state)
    {
        ReturningOne? returning = state.Returning?[0];
        EntityDefinition? first = returning is { } former ? _options.Entities.Find(former.What) : null;
        if (returning is not null && first is null)
        {
            SetState(rule, Wait(rule, state.WithoutFirst(), 0));
            return;
        }
        EntityId? at = FindPoint(rule, spawner, ref state, out bool hasPlace);
        if (at is null || (first ?? wave.What?.Definition ?? DrawOne(rule, wave)) is not { } what)
        {
            bool reports = !hasPlace && !state.HasReported;
            SetState(rule, Wait(rule, state, SecondsBetweenTries) with { HasReported = state.HasReported || reports });
            if (reports)
            {
                rule.ReportError("It is nowhere, and so is all that 'at' names, so nothing can appear.");
            }
            return;
        }
        SetState(rule, Wait(rule, state, 0));
        EntityId owner = rule.Owner;
        int number = returning?.Number ?? state.Made + 1;
        int ofWave = returning?.Wave ?? state.Wave;
        IReadOnlyList<RuleParameters> gives = spawner.WaveAt(ofWave).Gives;
        EntityMaker.Make(
            rule,
            _options.Entities,
            what,
            1,
            EntityMaker.PlaceAt(rule.World, at.Value),
            spawner.Within ?? _options.Entities.SpawnWithin,
            entity => entity with
            {
                States = [.. entity.States, _spawners.MakerOf(owner, number, ofWave, state.StartedBy)],
                Rules = [new Spawned(), .. entity.Rules, .. gives],
            },
            (after, who) =>
            {
                if (after.Exists(who))
                {
                    Count(after, spawner, who, ofWave, returning);
                }
                else
                {
                    after.Request(_tells.Placed, new SpawnPlaced(owner, who)).Then((landed, placed) => Count(landed, spawner, placed.Who, ofWave, returning));
                }
            },
            static (after, _) =>
            {
                if (after.Exists(after.Id))
                {
                    SetState(after, Wait(after, State(after) with { NextPoint = State(after).NextPoint + 1 }, SecondsBetweenTries));
                }
            });
    }

    // Once for each entity that appears.
    [IgnoreAllocation]
    private EntityDefinition? DrawOne(RuleContext rule, SpawnWave wave)
    {
        try
        {
            return _options.Entities.DrawOne(wave.Table!.Definition, rule);
        }
        catch (Exception error)
        {
            rule.ReportFailure($"Drawing from the table '{wave.Table!.Id}'", rule.Owner, error);
            return null;
        }
    }

    private void Count(RuleContext rule, Spawner spawner, EntityId who, int wave, ReturningOne? returning)
    {
        bool isThere = rule.Exists(rule.Id);
        // It died or was removed after it had asked for this one.
        if (spawner.ChildrenDie && (!isThere || State(rule).IsDead))
        {
            EndChild(rule, who);
        }
        if (!isThere)
        {
            return;
        }
        SpawnerState state = State(rule);
        state = state with { Made = returning is null ? state.Made + 1 : state.Made, Alive = state.Alive + 1, NextPoint = state.NextPoint + 1 };
        if (returning is not null)
        {
            state = state.WithoutFirst();
        }
        else if (state.Wave == wave)
        {
            state = state with { MadeInWave = state.MadeInWave + 1, Owed = Math.Max(0, state.Owed - 1) };
            // The turn had to wait for longer than until the next one.
            if (state is { IsReady: true, Owed: 0 })
            {
                state = state with { IsReady = false };
                if (!Parameters(rule).WaveAt(wave).KeepsBeat)
                {
                    rule.StartTimer(Clock.Turn, Parameters(rule).WaveAt(wave).Every, countsWhileAsleep: true);
                }
            }
        }
        SetState(rule, state);
        rule.Request(_tells.Spawned, new SpawnedOne(rule.Owner, who, returning?.Number ?? state.Made, wave) { IsReturning = returning is not null });
    }

    private EntityId? FindPoint(RuleContext rule, Spawner spawner, ref SpawnerState state, out bool hasPlace)
    {
        WorldView world = rule.World;
        hasPlace = false;
        float waitsWhileNear = spawner.FirstAtOnce && !state.HasLostAny ? 0 : spawner.WaitsWhileNear;
        int count = Math.Max(1, spawner.At.Count);
        for (int index = 0; index < count; index++)
        {
            int next = (state.NextPoint + index) % count;
            EntityId at = rule.Owner;
            if (spawner.At.Count > 0 && !world.TryFind(spawner.At[next].Id, out at))
            {
                // The regions make only some of a level in a step, so the spawner may be there first.
                hasPlace |= WorldRegions.WillBeMade(world, spawner.At[next].Id);
                continue;
            }
            if (!world.TryGetPlace(at, out _) && !world.IsVolume(at))
            {
                continue;
            }
            hasPlace = true;
            if (!world.IsAway(at) && !IsSomebodyNear(rule, at, waitsWhileNear))
            {
                state = state with { NextPoint = next };
                return at;
            }
        }
        return null;
    }

    private bool IsSomebodyNear(RuleContext rule, EntityId at, float radius)
    {
        if (radius <= 0)
        {
            return false;
        }
        WorldView world = rule.World;
        using RentedList<EntityId> near = new();
        world.FindNear(EntityMaker.PlaceAt(world, at).Place.Position, radius, near.List);
        foreach (EntityId one in near.List)
        {
            if (CountsAsNear(rule, one))
            {
                return true;
            }
        }
        return false;
    }

    private bool CountsAsNear(RuleContext rule, EntityId who)
    {
        try
        {
            return _options.CountsAsNear!(rule.World, who);
        }
        catch (Exception error)
        {
            rule.ReportFailure("Whether somebody keeps a spawner waiting", who, error);
            return false;
        }
    }

    private static SpawnerState Wait(RuleContext rule, in SpawnerState state, float seconds)
    {
        rule.StartTimer(Clock.Try, seconds, countsWhileAsleep: true);
        return state with { IsBlocked = true };
    }
}
