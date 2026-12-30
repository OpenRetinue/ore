// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions.Incoming;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

internal sealed partial class BrainRule
{
    // Those who come into the world together decide one after the other.
    public void React(RuleContext rule, in Attached happened)
    {
        EndOrdersOfOthers(rule);
        double draw = rule.Random.NextDouble();
        SetState(rule, new BrainState { Draw = draw, BeatAt = Parameters(rule) is { Every: { } every, BeatsInFight: null } ? TickAfter(rule, every * rule.Random.NextDouble()) : null });
        rule.StartTimer(BrainTimer.First, (float)(rule.Random.NextDouble() * Parameters(rule).Period));
    }

    public void React(RuleContext rule, in Ended happened)
    {
        TellTarget(rule, default);
        LetGoOfUses(rule);
    }

    public void React(RuleContext rule, in FellAsleep happened)
    {
        if ((happened.Reasons & SleepReasons.NotStrongest) != SleepReasons.None)
        {
            TellTarget(rule, default);
            LetGoOfUses(rule);
        }
    }

    // What has come to its wind-up goes on to its end, whoever decides from now on.
    private void LetGoOfUses(RuleContext rule)
    {
        using RentedList<EntityId> started = new();
        rule.World.FindRulesAttachedBy(rule.Id, started.List);
        foreach (EntityId order in started.List)
        {
            if (LetGo(rule, order) && State(rule).Order == new WeakId(order))
            {
                SetState(rule, State(rule) with { Order = default, Target = default });
            }
        }
    }

    public void React(RuleContext rule, in Awoke happened)
    {
        EndOrdersOfOthers(rule);
        // A change of weapons that was broken off is decided anew, or it would begin after each blow and never end.
        if (rule.World.TryResolve(State(rule).Order, out EntityId order) && rule.World.GetParameters(order) is UseAbility { Set: { } set }
            && rule.World.GetChosenSet(rule.Owner) != set)
        {
            rule.End(order);
        }
        SetDue(rule, atOnce: true);
    }

    public void React(RuleContext rule, in SetChosen happened)
    {
        if (Parameters(rule).LeastSecondsOfSet is not { } seconds)
        {
            return;
        }
        if (seconds > 0)
        {
            KeepSet(rule, seconds);
            return;
        }
        using RentedList<EntityId> rules = new();
        rule.World.FindRules(rule.Owner, rules.List);
        foreach (EntityId one in rules.List)
        {
            if (rule.World.GetParameters(one) is KeepsSet)
            {
                rule.End(one);
            }
        }
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static void KeepSet(RuleContext rule, float seconds) => rule.Attach(new Attach(rule.Owner, new KeepsSet(seconds)), out _).MayBeRefused();

    public void React(RuleContext rule, in Woke happened) => SetDue(rule, atOnce: true);

    public void React(RuleContext rule, in Noticed happened) => SetDue(rule, atOnce: false, happened.HeardFrom);

    public void React(RuleContext rule, in NearnessChanged happened) => SetDue(rule, atOnce: false);

    public void React(RuleContext rule, in ThreatRose happened)
    {
        if (!(happened.IsByMood && WaitsWithNews(rule)))
        {
            SetDue(rule, atOnce: false, happened.HeardFrom);
        }
    }

    public void React(RuleContext rule, in ThreatFell happened)
    {
        if (State(rule).Target == new WeakId(happened.Other) && !(happened.IsByMood && WaitsWithNews(rule)))
        {
            SetDue(rule, atOnce: false);
        }
    }

    // What a mood does as news raises it comes no sooner than the news. The mood asks for the decision by itself.
    private static bool WaitsWithNews(RuleContext rule) => Parameters(rule).NewsDelay is not null && State(rule).IsDue;

    public void React(RuleContext rule, in Rethink happened) => SetDue(rule, atOnce: false, happened.HeardFrom);

    public void React(RuleContext rule, in BeginBeats happened)
    {
        // Without a next beat there are none, they rest, or one waits already.
        if (State(rule) is { BeatAt: not null } state)
        {
            SetState(rule, state with { BeatAt = rule.Tick });
            SetDue(rule, atOnce: false);
        }
    }

    public void React(RuleContext rule, in ProjectileAimed happened)
    {
        // Most answer no shot, so that is asked first.
        if ((_options.Warnings & BrainWarnings.Shots) != 0 && _brains.AnswersShots(rule.World, rule.Owner, Parameters(rule)) && IsOfEnemy(rule, happened.Projectile))
        {
            SetDue(rule, atOnce: false, isBlow: true);
        }
    }

    public void React(RuleContext rule, in ProjectileAimedAtOther happened)
    {
        if (_brains.AnswersShotsAtOthers(rule.World, rule.Owner, Parameters(rule)) && IsOfEnemy(rule, happened.Projectile))
        {
            SetDue(rule, atOnce: false, isBlow: true);
        }
    }

    private bool IsOfEnemy(RuleContext rule, EntityId projectile) =>
        Abilities.GetSourceOfShot(rule.World, projectile) is var source && rule.World.Exists(source) && _options.IsHostile(rule.World, source, rule.Owner);

    public void React(RuleContext rule, in BlowAimed happened)
    {
        Brain brain = Parameters(rule);
        if (!_brains.AnswersBlows(rule.World, rule.Owner, brain) || !_options.IsHostile(rule.World, happened.User, rule.Owner)
            || (brain.BlowNoticeChance < 1 && rule.Random.NextDouble() >= brain.BlowNoticeChance))
        {
            return;
        }
        double seconds = brain.ReactionSeconds + (brain.ReactionSpreadSeconds > 0 ? rule.Random.NextDouble() * brain.ReactionSpreadSeconds : 0);
        IncomingBlow blow = new(new WeakId(happened.Action), Math.Max(rule.Tick + 1, TickAfter(rule, seconds)),
            rule.Tick + (long)MathF.Round(happened.WindUp * rule.World.TicksPerSecond));
        BrainState state = State(rule);
        if (blow.NoticedAt < blow.LandsAt && !(state.Incoming.LandsAt <= blow.LandsAt && state.Incoming.IsComing(rule.World)))
        {
            SetState(rule, state with { Incoming = blow });
        }
    }

    public void React(RuleContext rule, in TelegraphAppeared happened)
    {
        if (rule.World.Exists(happened.Source) && _options.IsHostile(rule.World, happened.Source, rule.Owner)
            && _brains.AnswersTelegraphs(rule.World, rule.Owner, Parameters(rule)))
        {
            SetDue(rule, atOnce: false, isBlow: true);
        }
    }

    // Whoever still has to take something in is not to react to it sooner.
    public void React(RuleContext rule, in AutocastChanged happened)
    {
        if (!State(rule).IsDue)
        {
            SetDue(rule, atOnce: true);
        }
    }

    // Its recovery is when something can come before the next use of an attack.
    public void ReactInRole(RuleContext rule, in AbilityUsed happened, AsSource role)
    {
        if (!happened.IsReaction)
        {
            LookForWhatComesBetween(rule, happened.Ability);
        }
    }

    // The recovery from a miss is as long.
    public void React(RuleContext rule, in AbilityMissed happened) => LookForWhatComesBetween(rule, happened.Ability);

    private void LookForWhatComesBetween(RuleContext rule, DefinitionId ability)
    {
        if (!State(rule).IsDue && _brains.ComesBetweenOrders(rule.World, rule.Owner, Parameters(rule)) && _options.Abilities?.Find(ability) is { IsImmediate: false })
        {
            SetDue(rule, atOnce: true);
        }
    }

    public void React(RuleContext rule, in StruckUnseen happened)
    {
        if (!Parameters(rule).Investigates)
        {
            return;
        }
        if (FindBlow(rule) == default)
        {
            RememberBlow(rule, happened);
        }
        // Whoever is on the way turns at once, or the walk to the place before could end meanwhile, and this one would count as seen.
        SetDue(rule, atOnce: IsOnTheWay(rule, State(rule)));
    }

    private static EntityId FindBlow(RuleContext rule) => rule.World.TryFindRule<Investigates>(rule.Owner, out EntityId blow, out _) ? blow : default;

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static void RememberBlow(RuleContext rule, in StruckUnseen blow) =>
        rule.Attach(new Attach(rule.Owner, new Investigates(blow.Other, blow.Place)), out _).MayBeRefused();

    private static bool IsOnTheWay(RuleContext rule, in BrainState state) =>
        Parameters(rule).Choices[state.Choice] is Investigate { Status: null } && rule.World.TryResolve(state.Order, out _);

    public void ReactToWatched(RuleContext rule, EntityId watched, in LeaderChanged happened)
    {
        if (_brains.WakesOn(Parameters(rule), ChoiceEvents.LeaderChanged))
        {
            // Where the one before was, such as where they fell, or else where the new one is.
            SetDue(rule, atOnce: false, PlaceOf(rule, happened.Before) ?? PlaceOf(rule, happened.Now));
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in WalkBegan happened) => FollowAfterRank(rule, watched);

    public void ReactToWatched(RuleContext rule, EntityId watched, in WalkEnded happened)
    {
        if (happened.NewWalk == default)
        {
            FollowAfterRank(rule, watched);
        }
    }

    private void FollowAfterRank(RuleContext rule, EntityId followed)
    {
        using RentedList<EntityId> rules = new();
        rule.World.FindRules(rule.Owner, rules.List);
        if (Parameters(rule).SecondsPerRank is not { } seconds
            || !new DecisionContext(_brains, rule.World, rule.Owner, rule.Id, Parameters(rule), rules.List).TryGetAnchor(out EntityId who, out _)
            || who != followed)
        {
            rule.StopWatching(followed);
            return;
        }
        BrainState state = State(rule);
        if (state.SetsOutAt is null)
        {
            double ranks = RankOf(rule.World, rule.Owner, followed) + rule.Random.NextDouble();
            SetState(rule, state with { SetsOutAt = TickAfter(rule, ranks * seconds) });
        }
    }

    private int RankOf(WorldView world, EntityId actor, EntityId followed)
    {
        if (!world.TryGetGroup(actor, out EntityId group))
        {
            return 0;
        }
        EntityId leader = world.GetLeader(group);
        using RentedList<EntityId> members = new();
        world.FindMembers(group, members.List);
        int rank = 0;
        foreach (EntityId member in members.List)
        {
            if (member == actor)
            {
                break;
            }
            rank += member != leader && member != followed && !world.IsAway(member) && _options.Life.CheckThatItCanAct(world, member) is null ? 1 : 0;
        }
        return rank;
    }

    public void React(RuleContext rule, in Forgotten happened)
    {
        BrainState state = State(rule);
        bool isTarget = rule.World.TryResolve(state.Order, out EntityId order)
            && rule.World.TryResolve(state.Target, out EntityId target)
            && target == happened.Other;
        if (isTarget && Remembers(rule, state, happened.Other))
        {
            return;
        }
        if (state.Kept != default && state.Kept == new WeakId(happened.Other))
        {
            SetState(rule, state with { Kept = default });
        }
        if (isTarget && !(state.IsAbility && _options.Abilities?.GoesOnWithoutTarget(rule.World, rule.Owner) == true))
        {
            rule.End(order);
        }
    }

    private bool Remembers(RuleContext rule, in BrainState state, EntityId target) =>
        Parameters(rule).Choices[state.Choice] is AgainstEnemies { RemembersTarget: true }
        && rule.World.Exists(target) && !rule.World.IsAway(target) && _options.Life.CheckThatItLives(rule.World, target) is null;

    public void ReactToTimer(RuleContext rule, BrainTimer timer, int times)
    {
        if (timer == BrainTimer.First)
        {
            rule.StartTimer(BrainTimer.Decide, Parameters(rule).Period, repeat: true);
        }
        // Something has just happened, and they still have to take it in.
        if (!State(rule).IsDue)
        {
            SetDue(rule, atOnce: true);
        }
    }

    public void React(RuleContext rule, in StartedRuleEnded happened)
    {
        BrainState state = State(rule);
        if (state.Order != new WeakId(happened.Rule))
        {
            return;
        }
        state = state with { Draw = rule.Random.NextDouble() };
        if (happened.Reason is EndReason.Finished or EndReason.Failed && Parameters(rule).Choices[state.Choice] is Investigate { Status: null } && FindBlow(rule) is var blow && blow != default)
        {
            rule.End(blow);
        }
        // Whoever hides is no longer chosen, so it is no failure, and they are not ignored once they are shown.
        bool isHidden = HidesFrom(rule, state);
        if (happened.Reason == EndReason.Failed && !isHidden && !BlamesTarget(state, happened.Why))
        {
            // They think again after the period.
            SetState(rule, state with { Order = default, Target = default });
            return;
        }
        if (happened.Reason == EndReason.Failed && !isHidden)
        {
            state = AfterFailure(rule, state);
        }
        else if (happened.Reason == EndReason.Finished && rule.World.TryResolve(state.Target, out EntityId reached))
        {
            ForgetFailure(rule, reached);
        }
        long tick = rule.Tick;
        double? share = null;
        float spread = Parameters(rule).ReactionSpreadSeconds;
        // All who were on somebody who falls lose their order in the same step.
        if (spread > 0 && state.Target != default
            && (!rule.World.TryResolve(state.Target, out EntityId target) || _options.Life.CheckThatItCanAct(rule.World, target) is not null))
        {
            share = rule.Random.NextDouble();
            tick = TickAfter(rule, share.Value * spread);
            tick = state.IsDue ? Math.Min(tick, Math.Max(state.DueTick, rule.Tick)) : tick;
        }
        SetState(rule, state with { Order = default, Target = default, IsDue = true, DueTick = tick, Share = share });
    }
}
