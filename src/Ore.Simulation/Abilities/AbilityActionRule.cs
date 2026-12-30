// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

internal sealed class AbilityActionRule : Rule<AbilityAction, AbilityActionState>, IAction, IReactTo<Attached>, IReactTo<Ended>, IReactTo<Harmed>, IReactTo<Struck>, IReactTo<StartedRuleEnded>,
        IReactToTimer<AbilityActionTimer>, IReactToWatched<Died>, IReactToWatched<Left>, IReactToWatched<Removed>, IReactToWatched<FellAsleep>, IReactToWatched<Ended>, IReactToWatched<ItemMoved>, IReactToWatched<ConditionBegan>, IReactToWatched<ConditionEnded>, IReactTo<ConditionBegan>, IReactTo<ConditionEnded>, IRefuse<PourItem>
{
    private static readonly Refusal IsInUse = new("somebody is about to use the item") { Kind = ItemRefusals.InUse };

    private readonly Abilities _abilities;
    private readonly AbilityStartedOperation _started;
    private readonly TellOperation<AbilityEnded> _ended;
    private readonly TellOperation<AbilityMissed> _missed;
    private readonly Action<RuleContext, EffectTaken> _paidAtStart;
    private readonly Action<RuleContext, EffectTaken> _tookEffect;
    private readonly Action<RuleContext, Refusal> _hadNoEffect;

    // The handlers are made once here, not for each action.
    [IgnoreAllocation]
    public AbilityActionRule(Abilities abilities, AbilityStartedOperation started, TellOperation<AbilityEnded> ended, TellOperation<AbilityMissed> missed)
    {
        _abilities = abilities;
        _started = started;
        _ended = ended;
        _missed = missed;
        _paidAtStart = PaidAtStart;
        _tookEffect = TookEffect;
        _hadNoEffect = HadNoEffect;
    }

    protected internal override bool EndsWhenItThrows => true;

    protected internal override StackId? GetStack(AbilityAction parameters) => _abilities.Options.Actions;

    protected internal override IEnumerable<ClaimKind> GetStoppedBy(AbilityAction parameters) =>
        _abilities.PlanOf(parameters.Ability.Definition).StoppedBy;

    // The recovery goes on, or two abilities in turn would skip it.
    public bool EndsFor(PresentRule action, in Attach order)
    {
        AbilityAction present = (AbilityAction)action.Parameters;
        UseAbility? next = order.Parameters as UseAbility;
        return (next is not null && _abilities.Orders.EndsAtOnce(action.World, order.Owner, present.Ability.Definition, next))
            || (present.Ability.Definition.MoveEnds
                // No order belongs to a reaction, so the next ability waits for its end.
                && !(present.IsReaction && next is not null)
                && !LetsMovesWait(action.World, action.Id, _abilities)
                && !(action.TryGetState(out AbilityActionState state) && state.Stage == AbilityStage.Recovery));
    }

    /// <summary>Whether a walk or a stop would wait for the effect by now.</summary>
    internal static bool LetsMovesWait(WorldView world, EntityId use, Abilities abilities)
    {
        if (world.GetParameters(use) is not AbilityAction { IsReaction: false } action || abilities.GetMoveEndsUntil(action.Ability.Definition) is not (< 1 and var from)
            || (world.TryGetState(use, out AbilityActionState state) && state.Stage != AbilityStage.WindUp))
        {
            return false;
        }
        // Times are whole steps, and a share of them can come out a little above one. Without the timer the effect is under way.
        const double Rounding = 1e-4;
        return world.GetSecondsOfTimer(use, AbilityActionTimer.Effect) is not { } passed || passed >= (from * action.WindUp) - Rounding;
    }

    public void React(RuleContext rule, in Attached happened)
    {
        AbilityAction action = Parameters(rule);
        AbilityDefinition ability = action.Ability.Definition;
        if (!action.IsReaction && _abilities.GetMoveEndsUntil(ability) < 1 && rule.World.GetAttachedBy(rule.Id) is var order && order != default)
        {
            rule.Watch(order);
        }
        if (action.Target.Who != default && action.Target.Who != rule.Owner)
        {
            rule.Watch(action.Target.Who);
        }
        if (action.Item != default)
        {
            rule.Watch(action.Item);
        }
        bool turnsOff = !action.HasPaid && Abilities.TurnsOff(rule.World, rule.Owner, ability);
        ShotsInTurn shots = _abilities.CountInTurn(rule.World, rule.Owner, ability) with { Left = 0 };
        SetState(rule, State(rule) with { TurnsOff = turnsOff, Shots = shots });
        NotePlace(rule);
        Face(rule);
        rule.Request(_started, new AbilityStarted(rule.Owner, ability.Id, action.Target, action.WindUp, Math.Max(action.Lasts, shots.GetSeconds()), action.Recovery) { IsReaction = action.IsReaction, Item = action.Item, Swing = action.Swing, AttachmentPoint = _abilities.FindAttachmentPoint(rule.World, rule.Owner, ability, action.Item) });
        if (ability.PaysAt == AbilityPayment.Start && !action.HasPaid && !turnsOff)
        {
            rule.Request(_abilities.TakeEffect, new TakeEffect(rule.Owner, ability, action.Target, Pays: true, HasEffect: false, action.IsReaction) { Rule = rule.Id, Group = Abilities.GroupOf(rule.World, rule.Owner), Item = action.Item, Harm = action.Harm })
                .Then(_paidAtStart)
                .IfRefused(static (rule, why) => rule.Fail(why));
        }
        else
        {
            WindUp(rule);
        }
    }

    private void WindUp(RuleContext rule)
    {
        AbilityAction action = Parameters(rule);
        rule.StartTimer(AbilityActionTimer.Effect, action.WindUp);
        if (_abilities.GetSettlesAt(action.Ability.Definition) is > 0 and < 1 and var settlesAt)
        {
            rule.StartTimer(AbilityActionTimer.Settles, settlesAt * action.WindUp);
        }
        if (_abilities.WarnsOfBlows && action.WindUp > 0 && action.Target.Who != default && action.Target.Who != rule.Owner && _abilities.PlanOf(action.Ability.Definition).StrikesTarget)
        {
            rule.Request(_abilities.TellBlowAimed, new BlowAimed(action.Target.Who, rule.Owner, action.Ability.Id, rule.Id, action.WindUp)).MayBeRefused();
        }
    }

    public void ReactToTimer(RuleContext rule, AbilityActionTimer timer, int times)
    {
        if (timer != AbilityActionTimer.Effect)
        {
            if (timer == AbilityActionTimer.Shot)
            {
                ShootNext(rule);
            }
            else if (timer == AbilityActionTimer.Blow)
            {
                StrikeNext(rule);
            }
            else if (timer == AbilityActionTimer.Over)
            {
                GoOver(rule);
            }
            else if (timer == AbilityActionTimer.Settles)
            {
                SettleReach(rule);
            }
            else if (FindMiss(rule) is { } missed)
            {
                // The order goes on from it as from a miss that ends at once.
                rule.Fail(missed);
            }
            else
            {
                rule.End();
            }
            return;
        }
        AbilityAction action = Parameters(rule);
        AbilityDefinition ability = action.Ability.Definition;
        // In a short wind-up both are due in one step.
        if (_abilities.GetSettlesAt(ability) is > 0 and < 1 && rule.StopTimer(AbilityActionTimer.Settles) && !SettleReach(rule))
        {
            return;
        }
        if (FindMiss(rule) is { } why)
        {
            HadNoEffect(rule, why);
            return;
        }
        AbilityTarget target = AimOf(rule);
        bool turnsOff = State(rule).TurnsOff;
        bool pays = ability.PaysAt == AbilityPayment.Effect && !turnsOff;
        // What this asks for lands before anybody hears of the effect. So nothing can end the action between the cost and what it is for.
        rule.Request(_abilities.TakeEffect, new TakeEffect(rule.Owner, ability, target, pays, HasEffect: true, action.IsReaction) { TurnsOff = turnsOff, Group = Abilities.GroupOf(rule.World, rule.Owner), Item = Abilities.ItemNow(rule.World, action.Item, State(rule).Item), Harm = action.Harm, Blow = _abilities.GetBlow(rule.World, rule.Owner, action) })
            .Then(_tookEffect)
            .IfRefused(_hadNoEffect);
    }

    // Gives whether the use goes on. One that has missed goes on to the time of its effect without it.
    private bool SettleReach(RuleContext rule)
    {
        AbilityAction action = Parameters(rule);
        if (_abilities.CheckReach(rule.World, rule.Owner, action.Ability.Definition, AimOf(rule), isAtEffect: true, Abilities.ItemNow(rule.World, action.Item, State(rule).Item), _abilities.GetBlow(rule.World, rule.Owner, action)) is not { } why)
        {
            return true;
        }
        if (action.Ability.Definition.MissEnds)
        {
            rule.Fail(why);
            return false;
        }
        SetState(rule, State(rule) with { Missed = why.Kind == AbilityReasons.TooFar ? AbilityMiss.TooFar : AbilityMiss.NoSight });
        return true;
    }

    private static Refusal? FindMiss(RuleContext rule) => State(rule).Missed switch
    {
        AbilityMiss.TooFar => Abilities.TooFar,
        AbilityMiss.NoSight => Abilities.NoSight,
        _ => null,
    };

    private void PaidAtStart(RuleContext rule, EffectTaken taken)
    {
        _abilities.Prices.BeginCooldowns(rule, rule.Owner, Parameters(rule).Ability.Definition);
        WindUp(rule);
    }

    private void TookEffect(RuleContext rule, EffectTaken taken)
    {
        (EntityId left, ShotsInTurn? shots) = _abilities.CarryOut(rule, rule.Owner, Parameters(rule).Ability.Definition, taken, Parameters(rule).IsReaction, Parameters(rule).Harm, Parameters(rule).Blows is { Count: > 0 } blows ? blows[0] : null);
        if (shots is not { Left: 0 })
        {
            SetState(rule, State(rule) with { LastAim = taken.Target.Point });
        }
        if (shots is { } known)
        {
            GoOn(rule, _abilities, new WeakId(left), known, taken.TurnsOff);
        }
        else
        {
            SetState(rule, State(rule) with { Stage = AbilityStage.Lasts, Left = new WeakId(left) });
        }
    }

    private void HadNoEffect(RuleContext rule, Refusal why)
    {
        AbilityAction action = Parameters(rule);
        AbilityMiss missed = why.Kind == AbilityReasons.TooFar ? AbilityMiss.TooFar : why.Kind == AbilityReasons.NoSight ? AbilityMiss.NoSight : AbilityMiss.None;
        if (action.Ability.Definition.MissEnds || missed == AbilityMiss.None)
        {
            rule.Fail(why);
            return;
        }
        // Something can have ended it in the same step.
        if (!rule.Exists(rule.Id))
        {
            return;
        }
        SetState(rule, State(rule) with { Missed = missed });
        rule.Request(_missed, new AbilityMissed(rule.Owner, action.Ability.Id, action.Target, why)).MayBeRefused();
        GoOn(rule, _abilities, left: default, shots: default, State(rule).TurnsOff);
    }

    /// <summary>Goes on once it is known how many shots are still to come, if the use has not ended before that.</summary>
    internal static void BeginShots(RuleContext rule, Abilities abilities, in ShotsInTurn shots)
    {
        if (rule.World.Exists(rule.Id))
        {
            GoOn(rule, abilities, State(rule).Left, shots, turnsOff: false);
        }
    }

    private static void GoOn(RuleContext rule, Abilities abilities, WeakId left, in ShotsInTurn shots, bool turnsOff)
    {
        float lasts = Math.Max(Parameters(rule).Lasts, shots.GetSeconds());
        bool strikesAgain = Parameters(rule).Blows.Count > 1 && !turnsOff && State(rule).Missed == AbilityMiss.None;
        bool goesOn = strikesAgain || (lasts > 0 && !turnsOff);
        if (IsWaitedFor(rule, abilities))
        {
            // As that order would have done now.
            if (shots.Left > 0 || goesOn)
            {
                SetState(rule, State(rule) with { Stage = AbilityStage.Lasts, Left = left });
                rule.End(rule.Id);
                return;
            }
            rule.Release(abilities.Options.Orders.Moves, rule.Owner);
        }
        SetState(rule, State(rule) with { Shots = shots });
        if (shots.Left > 0)
        {
            NoteAim(rule);
            rule.StartTimer(AbilityActionTimer.Shot, shots.Every, repeat: true);
        }
        if (strikesAgain)
        {
            NotePlace(rule);
            AwaitBlow(rule, 1);
        }
        if (goesOn)
        {
            // Without a time of its own the use goes on only for its blows, and what it has left stays.
            bool endsWithIt = Parameters(rule).Ability.Definition.Lasts is not null || shots.GetSeconds() > 0;
            SetState(rule, State(rule) with { Stage = AbilityStage.Lasts, Left = endsWithIt ? left : default });
            rule.StartTimer(AbilityActionTimer.Over, lasts);
        }
        else
        {
            SetState(rule, State(rule) with { Left = default });
            Recover(rule);
        }
    }

    private void ShootNext(RuleContext rule)
    {
        ShotsInTurn shots = State(rule).Shots;
        (NavigationPlace aim, ShotsInTurn after) = _abilities.ShootNext(rule, Parameters(rule), Abilities.ItemNow(rule.World, Parameters(rule).Item, State(rule).Item), shots, State(rule).LastAim);
        SetState(rule, State(rule) with { Shots = after, LastAim = aim });
        if (shots.Left == 1)
        {
            rule.StopTimer(AbilityActionTimer.Shot);
        }
    }

    private static void AwaitBlow(RuleContext rule, int next)
    {
        IReadOnlyList<SwungBlow> blows = Parameters(rule).Blows;
        int perSecond = rule.World.TicksPerSecond;
        SetState(rule, State(rule) with { NextBlow = next });
        rule.StartTimer(AbilityActionTimer.Blow, (float)((double)(blows[next].GetStep(perSecond) - blows[next - 1].GetStep(perSecond)) / perSecond));
    }

    private void StrikeNext(RuleContext rule)
    {
        AbilityAction action = Parameters(rule);
        int index = State(rule).NextBlow;
        // The swing is that of another weapon than the one in hand by now.
        if (!_abilities.IsSwungWith(rule.World, rule.Owner, action))
        {
            EndBlows(rule);
            return;
        }
        NotePlace(rule);
        if (_abilities.HasWeaponFor(rule.World, rule.Owner, action.Blows[index]) && AimOfNextBlow(rule, index) is { } target)
        {
            StrikeAt(rule, action, target, index);
        }
        if (index + 1 < action.Blows.Count)
        {
            AwaitBlow(rule, index + 1);
        }
        else
        {
            EndBlows(rule);
        }
    }

    private static void EndBlows(RuleContext rule)
    {
        SetState(rule, State(rule) with { NextBlow = 0 });
        if (State(rule).IsOver)
        {
            GoOver(rule);
        }
    }

    private void StrikeAt(RuleContext rule, AbilityAction action, AbilityTarget target, int index)
    {
        AbilityDefinition ability = action.Ability.Definition;
        AbilityNextBlow told = new(rule.Owner, ability.Id, target, action.Blows[index].Number, action.IsReaction)
        {
            Missed = _abilities.CheckReach(rule.World, rule.Owner, ability, target, isAtEffect: true, Abilities.ItemNow(rule.World, action.Item, State(rule).Item), _abilities.GetBlow(rule.World, rule.Owner, action, index)),
        };
        Request<NextBlowAimed> request = rule.Request(_abilities.NextBlow, new NextBlow(told, ability));
        if (told.Missed is null)
        {
            request.Then((Abilities: _abilities, Index: index), static (rule, aimed, blow) =>
            {
                // Something can have ended the use in the same step.
                if (rule.World.Exists(rule.Id))
                {
                    blow.Abilities.StrikeAgain(rule, Parameters(rule), aimed.Target, Parameters(rule).Blows[blow.Index]);
                }
            });
        }
        else
        {
            _abilities.PassTurn(rule, action, action.Blows[index]);
        }
        request.MayBeRefused();
    }

    // Without its target only an area goes on, where that was last.
    private AbilityTarget? AimOfNextBlow(RuleContext rule, int index)
    {
        AbilityAction action = Parameters(rule);
        AbilityDefinition ability = action.Ability.Definition;
        return _abilities.IsInDirection(ability, action.Target) ? _abilities.FindTargetNow(rule.World, rule.Owner, ability, action.Target, _abilities.GetBlow(rule.World, rule.Owner, action, index))
            : _abilities.CheckTarget(rule.World, rule.Owner, ability, action.Target) is null ? action.Target
            : _abilities.PlanOf(ability).StrikesInArea && State(rule).LastPlace is { } last ? new AbilityTarget(last)
            : null;
    }

    // The shots and the blows that are still to come are waited for.
    private static void GoOver(RuleContext rule)
    {
        if (State(rule).NextBlow > 0)
        {
            SetState(rule, State(rule) with { IsOver = true });
        }
        else if (State(rule).Shots.Left > 0)
        {
            rule.StartTimer(AbilityActionTimer.Over, 0);
        }
        else
        {
            Recover(rule);
        }
    }

    private static void NoteAim(RuleContext rule)
    {
        if (PlannedEffect.TryGetAim(rule.World, rule.Owner, Parameters(rule).Target.Who, out TargetShape shape))
        {
            SetState(rule, State(rule) with { LastAim = new(shape.Middle) });
        }
    }

    public void React(RuleContext rule, in Harmed happened) => Interrupt(rule, happened.Outcome);

    public void React(RuleContext rule, in Struck happened) => Interrupt(rule, happened.Outcome);

    private static readonly Refusal HarmEnded = new("harm has ended it") { Kind = AbilityReasons.Interrupted };

    private static void Interrupt(RuleContext rule, in HarmOutcome harm)
    {
        if (Parameters(rule).Ability.Definition.HarmEnds && State(rule).Stage != AbilityStage.Recovery && harm.LifeLost > 0)
        {
            rule.Fail(HarmEnded);
        }
    }

    public void React(RuleContext rule, in StartedRuleEnded happened) => EndWithWhatIsLeft(rule, _abilities, new WeakId(happened.Rule));

    /// <summary>Goes over to the recovery if what has ended, or did not begin since its target is gone, is what the use goes on for. Without it there is nothing to go on with.</summary>
    internal static void EndWithWhatIsLeft(RuleContext rule, Abilities abilities, WeakId left)
    {
        if (State(rule).Stage == AbilityStage.Lasts && left == State(rule).Left)
        {
            SetState(rule, State(rule) with { Left = default });
            DelayedRule.EndWithAction(rule, abilities);
            GoOver(rule);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Died happened) => LoseTarget(rule, watched);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Left happened) => LoseTarget(rule, watched);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened) => LoseTarget(rule, watched);

    // Another order has taken the place of its own, or one to stop has come.
    public void ReactToWatched(RuleContext rule, EntityId watched, in Ended happened)
    {
        if (happened.Reason is EndReason.Cancelled or EndReason.Replaced)
        {
            LetMovesWait(rule);
        }
    }

    // Another was put in front of its own.
    public void ReactToWatched(RuleContext rule, EntityId watched, in FellAsleep happened)
    {
        if ((happened.Reasons & SleepReasons.NotStrongest) != SleepReasons.None)
        {
            LetMovesWait(rule);
        }
    }

    // The claim keeps the user in their place, and tells at the effect that something waits for it.
    private void LetMovesWait(RuleContext rule)
    {
        if (LetsMovesWait(rule.World, rule.Id, _abilities))
        {
            rule.Claim(_abilities.Options.Orders.Moves.On(rule.Owner, priority: 1)).MayBeRefused();
        }
    }

    private static bool IsWaitedFor(RuleContext rule, Abilities abilities)
    {
        foreach (HeldClaim claim in rule.World.GetClaims(rule.Owner, abilities.Options.Orders.Moves))
        {
            if (claim.Rule == rule.Id)
            {
                return true;
            }
        }
        return false;
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in ConditionBegan happened)
    {
        if (!rule.World.CanTarget(rule.Owner, watched))
        {
            LoseTarget(rule, watched);
        }
        else
        {
            LookAtSides(rule, happened.Kind);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in ConditionEnded happened) => LookAtSides(rule, happened.Kind);

    public void React(RuleContext rule, in ConditionBegan happened) => LookAtSides(rule, happened.Kind);

    public void React(RuleContext rule, in ConditionEnded happened) => LookAtSides(rule, happened.Kind);

    // Nobody swings at a friend to the end.
    private void LookAtSides(RuleContext rule, ClaimKind changed)
    {
        AbilityAction action = Parameters(rule);
        if (!rule.World.IsControl(changed) || State(rule).Stage != AbilityStage.WindUp || action.Target.Who == default
            || _abilities.CheckTarget(rule.World, rule.Owner, action.Ability.Definition, action.Target) is not { } why)
        {
            return;
        }
        if (_abilities.PlanOf(action.Ability.Definition).IsForPoint)
        {
            NotePlace(rule);
        }
        else
        {
            rule.Fail(why);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in ItemMoved happened)
    {
        if (Abilities.IsPoured(rule.World, happened) && watched == Abilities.ItemNow(rule.World, Parameters(rule).Item, State(rule).Item))
        {
            SetState(rule, State(rule) with { Item = new WeakId(happened.Became) });
            rule.Watch(happened.Became);
        }
    }

    // Nobody drinks from a bottle that is empty or gone by then.
    public Refusal? Refuse(RuleAnswer rule, in PourItem request, Role role) =>
        State(rule).Stage == AbilityStage.WindUp && Parameters(rule).Item != default
            && request.From == Abilities.ItemNow(rule.World, Parameters(rule).Item, State(rule).Item) ? IsInUse : null;

    public void React(RuleContext rule, in Ended happened) =>
        rule.Request(_ended, new AbilityEnded(rule.Owner, Parameters(rule).Ability.Id, happened.Reason, State(rule) is { Stage: not AbilityStage.WindUp, Missed: AbilityMiss.None })).MayBeRefused();

    private static void Recover(RuleContext rule)
    {
        WeakId left = State(rule).Left;
        rule.StopTimer(AbilityActionTimer.Over);
        SetState(rule, State(rule) with { Stage = AbilityStage.Recovery, Left = default });
        if (rule.World.TryResolve(left, out EntityId present))
        {
            rule.End(present);
        }
        rule.StartTimer(AbilityActionTimer.Done, Parameters(rule).Recovery);
    }

    private static void NotePlace(RuleContext rule)
    {
        if (AbilityReach.PlaceOf(rule.World, Parameters(rule).Target) is { } place)
        {
            SetState(rule, State(rule) with { LastPlace = place });
        }
    }

    internal static Face FaceAt(RuleContext rule, NavigationPlace point) => rule.World.PerWorld<SharedParameters<PointToFace, Face>>().Get(new(point));

    internal static Face FaceTo(RuleContext rule, EntityId who) => rule.World.PerWorld<SharedParameters<BodyToFace, Face>>().Get(new(who));

    private readonly record struct PointToFace(NavigationPlace Point) : IMakesParameters<Face>
    {
        public Face Make() => new(place: Point);
    }

    private readonly record struct BodyToFace(EntityId Who) : IMakesParameters<Face>
    {
        public Face Make() => new(Who);
    }

    private static void Face(RuleContext rule)
    {
        AbilityTarget target = Parameters(rule).Target;
        if (target.Point is { } point)
        {
            rule.Attach(rule.Owner, FaceAt(rule, point), Lasts.WithRule);
        }
        else if (target.Who != rule.Owner && rule.World.TryGetPlace(target.Who, out _))
        {
            rule.Attach(rule.Owner, FaceTo(rule, target.Who), Lasts.WithRule);
        }
        else if (rule.World.TryGetTarget(target.Who, out TargetShape shape) && shape.IsVolume && rule.World.TryGetPlace(rule.Owner, out NavigationPlace own))
        {
            rule.Attach(rule.Owner, FaceAt(rule, new(shape.GetClosestPoint(own.Position))), Lasts.WithRule);
        }
    }

    // What is for a point too goes off where its target was.
    private AbilityTarget AimOf(RuleContext rule)
    {
        AbilityAction action = Parameters(rule);
        if (_abilities.IsInDirection(action.Ability.Definition, action.Target))
        {
            return _abilities.FindTargetNow(rule.World, rule.Owner, action.Ability.Definition, action.Target, _abilities.GetBlow(rule.World, rule.Owner, action));
        }
        return _abilities.CheckTarget(rule.World, rule.Owner, action.Ability.Definition, action.Target) is not null
            && _abilities.PlanOf(action.Ability.Definition).IsForPoint && State(rule).LastPlace is { } last
            ? new AbilityTarget(last)
            : action.Target;
    }

    private void LoseTarget(RuleContext rule, EntityId watched)
    {
        if (watched == Parameters(rule).Target.Who && State(rule).Shots.Left > 0)
        {
            NoteAim(rule);
        }
        if (watched == Parameters(rule).Target.Who && State(rule).NextBlow > 0)
        {
            NotePlace(rule);
        }
        AbilityPlan plan = _abilities.PlanOf(Parameters(rule).Ability.Definition);
        if (watched != Parameters(rule).Target.Who || State(rule).Stage != AbilityStage.WindUp || (plan.IsForTheDead && rule.World.CanTarget(rule.Owner, watched)))
        {
            return;
        }
        if (plan.IsForPoint)
        {
            NotePlace(rule);
        }
        else
        {
            rule.Fail(Refusal.Gone);
        }
    }
}
