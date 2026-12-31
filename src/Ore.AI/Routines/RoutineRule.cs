// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.AI.Decisions;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.TimeOfDay;

namespace Ore.AI.Routines;

/// <param name="Sleeps">Whether they sleep since nobody is near. Whoever is away for another reason is brought back by whatever has sent them away.</param>
/// <param name="HasJumped">Whether the clock has jumped and they have not been looked at since.</param>
/// <param name="Face">What turns them at their place, or the default.</param>
/// <param name="Reached">Which entry they have come to the place of, or null while they are on the way to that of the present one.</param>
/// <param name="FoughtFrom">Where the last fight found them, or null.</param>
/// <param name="WaitsForGround">Whether they sleep and the region of their place is not loaded.</param>
/// <param name="Keeper">What keeps them awake on the way to a place in sight, though nobody is near them, or the default.</param>
internal readonly record struct RoutineState(bool Sleeps, bool HasJumped, WeakId Face, int? Reached = null, KeptPlace? FoughtFrom = null, bool WaitsForGround = false, WeakId Keeper = default);

internal enum RoutineTimer
{
    Look,
}

[JsonSerializable(typeof(RoutineState))]
internal sealed partial class RoutineForms : JsonSerializerContext;

/// <summary>Puts whoever nobody sees to where they belong, and notices when they are there. The walk is that of their brain.</summary>
internal sealed class RoutineRule(GameRoutines routines)
    : Rule<Routine, RoutineState>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<FellAsleep>, IReactTo<Ended>, IReactTo<Left>, IReactTo<Returned>, IReactTo<BodyPut>, IReactTo<WalkBegan>,
        IReactTo<WalkEnded>, IReactTo<TargetChanged>, IReactToWatched<HourStruck>, IReactToWatched<ClockChanged>, IReactToWatched<RegionLoaded>, IReactToTimer<RoutineTimer>
{
    // As often as a brain decides by default.
    private const float LookSeconds = 0.5f;
    private const float RetrySeconds = 1;

    private static readonly StackId Stack = new("ai:routine");
    private static readonly KeepsAwake AroundThem = new();

    private readonly GameRoutines _routines = routines;

    protected override StackId? GetStack(Routine parameters) => Stack;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<Routine> arriving) => StackAnswer.Replace;

    protected override bool IsLasting(Routine parameters) => true;

    protected override RoutineState GetLasting(WorldView world, EntityId rule, in RoutineState state) => default;

    protected override SleepReasons GetStaysAwakeWhile(Routine parameters) => SleepReasons.OwnerAway;

    protected override string? FindFault(Routine parameters) => _routines.FindFault(parameters);

    public void React(RuleContext rule, in Attached happened) => Begin(rule);

    // Also whoever is made again from a record.
    public void React(RuleContext rule, in Awoke happened) => Begin(rule);

    private void Begin(RuleContext rule)
    {
        rule.Watch(rule.World.Entity);
        Look(rule, _routines.IsNewOfLevel(rule.World, rule.Owner) ? RoutineSight.New : RoutineSight.Usual);
    }

    public void React(RuleContext rule, in FellAsleep happened)
    {
        KeepAwake(rule, keeps: false);
        Leave(rule);
    }

    public void React(RuleContext rule, in Ended happened)
    {
        if (happened.Reason == EndReason.OwnerRemoved)
        {
            WarnOfRemoval(rule);
            return;
        }
        if (rule.Exists(rule.Owner))
        {
            SetInPlace(rule, isThere: false);
        }
    }

    public void React(RuleContext rule, in Left happened)
    {
        bool sleeps = happened is { StaysInVolumes: true, KeepsBonds: false };
        SetState(rule, State(rule) with { Sleeps = sleeps });
        // The regions make people asleep.
        Look(rule, sleeps && rule.World.CameInThisStep(rule.Owner) ? RoutineSight.New : RoutineSight.Hidden);
    }

    public void React(RuleContext rule, in Returned happened)
    {
        RoutineState state = State(rule);
        SetState(rule, state with { Sleeps = false });
        Look(rule, state.Sleeps ? RoutineSight.Hidden : RoutineSight.Usual);
    }

    public void React(RuleContext rule, in BodyPut happened) => Settle(rule, _routines.Judge(rule.World, rule.Owner, rule.Id));

    public void React(RuleContext rule, in WalkBegan happened) => Leave(rule);

    public void React(RuleContext rule, in WalkEnded happened) => Settle(rule, _routines.Judge(rule.World, rule.Owner, rule.Id));

    public void React(RuleContext rule, in TargetChanged happened)
    {
        if (happened.Before == default && rule.World.TryKeepPlaceOf(rule.Owner, out KeptPlace place))
        {
            SetState(rule, State(rule) with { FoughtFrom = place });
        }
        Settle(rule, _routines.Judge(rule.World, rule.Owner, rule.Id));
    }

    // Whoever is awake notices it with the next decision of their brain.
    public void ReactToWatched(RuleContext rule, EntityId watched, in HourStruck happened)
    {
        if (rule.World.IsAway(rule.Owner))
        {
            rule.StartTimer(RoutineTimer.Look, 0);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in ClockChanged happened)
    {
        if (happened.IsJump)
        {
            SetState(rule, State(rule) with { HasJumped = true });
            rule.StartTimer(RoutineTimer.Look, 0);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in RegionLoaded happened)
    {
        if (State(rule).WaitsForGround)
        {
            ReactToTimer(rule, RoutineTimer.Look, times: 1);
        }
    }

    public void ReactToTimer(RuleContext rule, RoutineTimer timer, int times)
    {
        bool isAway = rule.World.IsAway(rule.Owner);
        if ((isAway || State(rule).HasJumped) && !rule.TryTakeTurn(_routines.Turns))
        {
            rule.StartTimer(RoutineTimer.Look, 0);
            return;
        }
        Look(rule, isAway ? RoutineSight.Hidden : RoutineSight.Usual);
    }

    private void Look(RuleContext rule, RoutineSight from)
    {
        WorldView world = rule.World;
        RoutineState state = State(rule);
        bool isAway = world.IsAway(rule.Owner);
        // First, since a condition or an answer of the game may throw. Those who come together look again one after the other.
        rule.StartTimer(RoutineTimer.Look, isAway ? RetrySeconds : from == RoutineSight.Usual ? LookSeconds : (float)rule.Random.NextDouble() * LookSeconds);
        bool sleeps = isAway && state.Sleeps;
        RoutineStanding standing = _routines.Judge(world, rule.Owner, rule.Id);
        bool isElsewhere = standing is { Entry: not null, IsNear: false };
        bool isToBePut = isElsewhere && !standing.IsBusy && (isAway ? sleeps : from != RoutineSight.Usual || state.HasJumped);
        bool waitsForGround = isToBePut && sleeps && WorldRegions.IsToBeLoaded(world, standing.Entry!.Where.Position);
        bool canBePut = isToBePut && !waitsForGround && GameRoutines.CanBePut(world, rule.Owner);
        bool isKept = world.TryResolve(state.Keeper, out _);
        bool isPlaceSeen = (canBePut || (isKept && isElsewhere)) && from != RoutineSight.New && _routines.MayBeSeen(world, standing.Entry!.Where);
        bool isPut = canBePut && !isPlaceSeen && (from != RoutineSight.Usual || !_routines.MayBeSeen(world, world.GetPlace(rule.Owner)));
        // Whoever sleeps cannot walk to a place in sight.
        bool keepsAwake = isPlaceSeen && (isAway ? sleeps : isKept) && _routines.IsUp(world, rule.Owner);
        if (isAway && !keepsAwake && (!isToBePut || waitsForGround))
        {
            rule.StopTimer(RoutineTimer.Look);
        }
        // Whoever is away for a scene is put once they are back.
        RoutineState next = state with { HasJumped = state.HasJumped && isAway && !sleeps, WaitsForGround = waitsForGround };
        if (next != state)
        {
            SetState(rule, next);
        }
        Settle(rule, standing);
        KeepAwake(rule, keepsAwake);
        if (isPut)
        {
            rule.PutBodies([new BodyPlacement(rule.Owner, standing.Entry!.Where, standing.Entry.FacingThere)], standing.Reach).MayBeRefused();
        }
    }

    // It counts as a source of the regions, so it ends as soon as they are there, belong elsewhere or cannot walk.
    private static void KeepAwake(RuleContext rule, bool keeps)
    {
        RoutineState state = State(rule);
        bool isKept = rule.World.TryResolve(state.Keeper, out EntityId keeper);
        if (keeps && !isKept)
        {
            rule.Attach(new Attach(rule.Owner, AroundThem) { Lasts = Lasts.WithRule }, out EntityId use).MayBeRefused();
            SetState(rule, state with { Keeper = new WeakId(use) });
        }
        else if (!keeps && isKept)
        {
            rule.End(keeper);
            SetState(rule, state with { Keeper = default });
        }
    }

    /// <summary>Finds where a leash counts from while somebody is on the way to the place of an entry: where their fight found them, or else where they are. Null once they have been there.</summary>
    [NoAllocation]
    internal static NavigationPlace? FindLeashOnTheWay(Brains brains, WorldView world, EntityId actor, EntityId rule, int entry) =>
        !world.TryGetState(rule, out RoutineState state) || state.Reached == entry ? null
            : state.FoughtFrom is { } place && brains.IsInFight(world, actor) ? HomeRule.InWorld(world, actor, place)
            : world.TryGetPlaceOnGround(actor, out NavigationPlace own) ? own
            : null;

    private void Settle(RuleContext rule, in RoutineStanding standing)
    {
        RoutineState state = State(rule);
        int? reached = standing.IsNear || state.Reached == standing.Index ? standing.Index : null;
        if (reached != state.Reached)
        {
            SetState(rule, state with { Reached = reached });
        }
        SetInPlace(rule, standing.IsInPlace);
        if (!rule.World.IsAway(rule.Owner))
        {
            TurnTo(rule, standing.IsInPlace ? standing.Entry!.FacingThere : null);
        }
    }

    private void Leave(RuleContext rule)
    {
        SetInPlace(rule, isThere: false);
        TurnTo(rule, facing: null);
    }

    private void SetInPlace(RuleContext rule, bool isThere)
    {
        if (rule.World.GetFact(_routines.InPlace, rule.Owner) != (isThere ? 1 : 0))
        {
            rule.Request(_routines.Stand, new StandInPlace(rule.Owner, isThere)).MayBeRefused();
        }
    }

    private static void TurnTo(RuleContext rule, float? facing)
    {
        RoutineState state = State(rule);
        bool turns = rule.World.TryResolve(state.Face, out EntityId present);
        if (facing is not { } angle)
        {
            if (turns)
            {
                rule.End(present);
                SetState(rule, state with { Face = default });
            }
            return;
        }
        if (!turns || ((Face)rule.World.GetParameters(present)).Facing != angle)
        {
            rule.Attach(new Attach(rule.Owner, FaceTo(angle)) { Lasts = Lasts.WithRule }, out EntityId use).MayBeRefused();
            SetState(rule, state with { Face = new WeakId(use) });
        }
    }

    // A parameter object, until rule parameters are structs. Whatever else turns them comes first.
    [IgnoreAllocation]
    private static Face FaceTo(float facing) => new(facing: facing) { Priority = -1 };

    [IgnoreAllocation]
    private static void WarnOfRemoval(RuleContext rule)
    {
        WorldView world = rule.World;
        if (State(rule).Sleeps && WorldRegions.AreIn(world) && !world.IsDead(rule.Owner) && world.PerWorld<Warned>() is { IsDone: false } warned)
        {
            warned.IsDone = true;
            rule.Warn("It is removed while nobody is near. Whoever has a routine is made again only once somebody comes near their place in the level, wherever they belong at that hour. "
                + "RegionOptions.Away keeps them with DepartureDelay.Never.");
        }
    }

    private sealed class Warned
    {
        public bool IsDone { get; set; }
    }
}
