// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Content;
using Ore.Physics;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.AI.Decisions.Choices;

internal sealed class UseAbilitiesChoice(Abilities abilities, Brains brains) : Choice<UseAbilities>
{
    private static readonly Refusal NotDrawn = new("its chance failed at this beat") { Kind = AbilityReasons.NoUse };
    private static readonly Refusal OutOfSight = new("they are out of sight") { Kind = AbilityReasons.NoUse };
    private static readonly Refusal NoEnemy = new("there is no enemy") { Kind = new("ai:no-enemy") };

    // About the radius of a body. An enemy who moves less than this leaves the point where it is, or each step of theirs would begin the approach anew.
    private const float LeastMoveMeters = 0.5f;

    private readonly Abilities _abilities = abilities;
    private readonly Brains _brains = brains;

    private readonly record struct Use(AbilityDefinition Ability, AbilityTarget Target, EntityId Who, AbilityWorth Worth);

    /// <summary>For whom an ability counts that is for no enemy. It is filled once an ability needs it.</summary>
    /// <param name="Own">The actor first, then their group and whom they guard.</param>
    /// <param name="Others">Who else is near and not hostile, the nearest first. Whether they are in sight is asked last.</param>
    /// <param name="Within">How far away the others can be, or null to leave them out.</param>
    private readonly record struct Friends(List<EntityId> Own, List<EntityId> Others, float? Within);

    protected override bool ComesBetweenOrders(WorldView world, EntityId actor, UseAbilities settings) =>
        settings.BetweenOrders is not null && _brains.Autocast.HasAny(world, actor, settings.Autocast);

    protected override Chosen Choose(in DecisionContext context, UseAbilities settings)
    {
        WorldView world = context.World;
        UseAbility? present = context.Present as UseAbility;
        bool isBusy = present is not null && (Abilities.IsUnderWay(world, context.Actor) || (present.Set is not null && world.TryGetSetSwitch(context.Actor, out _)));
        bool isOn = _brains.Autocast.HasAny(world, context.Actor, settings.Autocast);
        if (isBusy && (!isOn || !KnowsImmediate(world, context.Actor, settings)))
        {
            return DecisionContext.Order(present!, context.Target);
        }
        if (!isOn)
        {
            return DecisionContext.No("nothing is switched on");
        }
        if (settings.Every is not null)
        {
            if (present is not null)
            {
                return DecisionContext.Order(present, context.Target);
            }
            if (context.BeatDraw is null)
            {
                return DecisionContext.No(settings.Beats == AbilityBeats.InFight ? "the next beat has not come yet, or there is no fight" : "the next beat has not come yet");
            }
            if (settings.BetweenOrders is { } between && !OrderGap.IsOpen(context, between))
            {
                return DecisionContext.No("the order under way does not wait now");
            }
        }
        using RentedList<EntityId> enemies = new();
        string why = settings.FindEnemies(context, enemies.List);
        // Who comes into question only if nothing can be used on the forced target.
        using RentedList<EntityId> others = new();
        bool isForced = context.TryGetForcedTarget(out EntityId forced) && enemies.List.Contains(forced);
        if (isForced)
        {
            others.List.AddRange(enemies.List);
            others.List.Remove(forced);
        }
        LeaveOnly(isForced ? forced : settings.KeptOf(context), enemies.List);
        using RentedList<EntityId> ownFriends = new();
        using RentedList<EntityId> otherFriends = new();
        Friends friends = new(ownFriends.List, otherFriends.List, settings.Friends == AbilityFriends.InSight ? settings.Within : null);
        if (settings.Every is not null)
        {
            bool isFound = TryFindUseAtBeat(context, settings, enemies.List, friends, out Use next);
            if (next.Who != forced && TurnsToOthers(context, settings, forced, enemies.List, others.List))
            {
                isFound = TryFindUseAtBeat(context, settings, enemies.List, friends, out next);
            }
            Chosen atBeat = isFound
                ? DecisionContext.Order(OrderOf(_abilities.ReferenceOf(next.Ability), next.Target, isOnce: true, set: null, settings), next.Who == context.Actor ? default : next.Who)
                : DecisionContext.No("no ability has passed its chance and is of use");
            return atBeat with { TakesBeat = true };
        }
        using RentedList<Use> uses = new();
        if (isBusy)
        {
            FindUses(context, settings, enemies.List, friends, FindCommonTarget(context, settings, enemies.List), uses.List, waiting: null, onlyImmediate: true);
            if (!HasUseOn(forced, uses.List) && TurnsToOthers(context, settings, forced, enemies.List, others.List))
            {
                uses.List.Clear();
                FindUses(context, settings, enemies.List, friends, FindCommonTarget(context, settings, enemies.List), uses.List, waiting: null, onlyImmediate: true);
            }
            if (uses.List.Count == 0)
            {
                return DecisionContext.Order(present!, context.Target);
            }
            Use beside = Draw(uses.List, context.Draw);
            return DecisionContext.Order(
                OrderOf(_abilities.ReferenceOf(beside.Ability), beside.Target, isOnce: true, set: null, settings), beside.Who == context.Actor ? default : beside.Who, isRenewed: true);
        }
        int? set = FindUsesOfBestSet(context, settings, present, enemies.List, friends, uses.List);
        if (!HasUseOn(forced, uses.List) && TurnsToOthers(context, settings, forced, enemies.List, others.List))
        {
            uses.List.Clear();
            set = FindUsesOfBestSet(context, settings, present, enemies.List, friends, uses.List);
        }
        if (uses.List.Count == 0 && !(isForced && forced != context.Target
            && present is { IsOnce: false } && TryFindUseOnceReady(context, settings, present.Ability.Definition, forced, uses.List)))
        {
            // One that repeats goes on all the same, and keeps its place around the target until it is ready again.
            return DecisionContext.No(enemies.List.Count == 0 ? why
                : settings.OnlyFirst ? "no ability is ready or of use, and only the first enemy counts" : "no ability is ready or of use");
        }
        Use drawn = Draw(uses.List, context.Draw);
        bool isOnce = settings.BetweenOrders is not null || !LeavesRoom(context, drawn.Ability);
        EntityId who = drawn.Who == context.Actor ? default : drawn.Who;
        bool isSameSet = set is null ? present?.Set is not { } asked || asked == world.GetChosenSet(context.Actor) : present?.Set == set;
        bool isSame = present is not null && isSameSet && present.Ability.Id == drawn.Ability.Id && IsSameAim(present.Target, drawn.Target);
        // The order that goes on is given again as it is, so that deciding the same makes no new one.
        if (isSame && present!.IsOnce == isOnce && !present.IsNext)
        {
            return DecisionContext.Order(present, who);
        }
        return DecisionContext.Order(OrderOf(_abilities.ReferenceOf(drawn.Ability), drawn.Target, isOnce, set, settings), who, isRenewed: present is not null && !isSame);
    }

    private static bool KnowsImmediate(WorldView world, EntityId actor, UseAbilities settings)
    {
        using RentedList<AbilityDefinition> known = new();
        Abilities.FindKnown(world, actor, known.List);
        foreach (AbilityDefinition ability in known.List)
        {
            if (ability.IsImmediate && settings.HasMarksOf(ability))
            {
                return true;
            }
        }
        return false;
    }

    private static void LeaveOnly(EntityId one, List<EntityId> enemies)
    {
        if (enemies.Contains(one))
        {
            enemies.Clear();
            enemies.Add(one);
        }
    }

    private static bool HasUseOn(EntityId who, List<Use> uses)
    {
        foreach (Use use in uses)
        {
            if (use.Who == who)
            {
                return true;
            }
        }
        return false;
    }

    // Asked once nothing was found for the forced target. What they only have to wait or pay for is no reason to turn, or a taunt would end with every cooldown.
    private bool TurnsToOthers(in DecisionContext context, UseAbilities settings, EntityId forced, List<EntityId> enemies, List<EntityId> others)
    {
        // While they change their set, what they can do with either is not there.
        if (others.Count == 0 || context.World.TryGetSetSwitch(context.Actor, out _) || CouldUseAnyWithSomeSet(context, settings, forced))
        {
            return false;
        }
        enemies.Clear();
        enemies.AddRange(others);
        LeaveOnly(settings.KeptOf(context), enemies);
        return true;
    }

    private bool CouldUseAnyWithSomeSet(in DecisionContext context, UseAbilities settings, EntityId enemy)
    {
        if (CouldUseAny(context, settings, enemy))
        {
            return true;
        }
        if (settings.OtherSets is null)
        {
            return false;
        }
        // Also while they keep the set in hand, which is only for a while.
        using RentedList<int> sets = new();
        context.World.FindSets(context.Actor, sets.List);
        sets.List.Remove(context.World.GetChosenSet(context.Actor));
        foreach (int set in sets.List)
        {
            if (context.World.AsIf(With(context.Actor, set), new QuestionAboutOne(this, context with { Set = set }, settings, enemy), static (_, question) => question.Ask()))
            {
                return true;
            }
        }
        return false;
    }

    private readonly ref struct QuestionAboutOne(UseAbilitiesChoice choice, DecisionContext context, UseAbilities settings, EntityId enemy)
    {
        private readonly DecisionContext _context = context;

        public bool Ask() => choice.CouldUseAny(_context, settings, enemy);
    }

    private bool CouldUseAny(in DecisionContext context, UseAbilities settings, EntityId enemy)
    {
        using RentedList<AbilityDefinition> known = new();
        Abilities.FindKnown(context.World, context.Actor, known.List);
        foreach (AbilityDefinition ability in known.List)
        {
            if (IsAmong(context, settings, ability) && CouldUse(context, settings, ability, enemy, alsoUnpaid: true, out _))
            {
                return true;
            }
        }
        return false;
    }

    // Whether it is of use on an enemy once it is ready.
    private bool CouldUse(in DecisionContext context, UseAbilities settings, AbilityDefinition ability, EntityId enemy, bool alsoUnpaid, out Use use)
    {
        use = default;
        if (ability.Ai.AimsAt == AbilityAimsAt.Self)
        {
            return false;
        }
        using AbilityWeighing weighing = Weigh(context, settings, ability);
        weighing.IgnoresCooldown = true;
        weighing.IgnoresPrice = alsoUnpaid;
        if (weighing.Check() is null)
        {
            Consider(context with { Notes = null }, ability, weighing, enemy, isEnemy: true, factor: 1, ref use);
        }
        return use.Ability is not null;
    }

    // An order that repeats begins again the moment it is ready, before the actor decides, and would go to the one before each time.
    private bool TryFindUseOnceReady(in DecisionContext context, UseAbilities settings, AbilityDefinition ability, EntityId enemy, List<Use> uses)
    {
        if (!CouldUse(context, settings, ability, enemy, alsoUnpaid: false, out Use use))
        {
            return false;
        }
        uses.Add(use);
        return true;
    }

    // What a question about another set needs from outside.
    private readonly ref struct Question(UseAbilitiesChoice choice, DecisionContext context, UseAbilities settings, List<EntityId> enemies, Friends friends, EntityId common, List<Use> uses)
    {
        private readonly DecisionContext _context = context;

        public bool Ask()
        {
            choice.FindUses(_context, settings, enemies, friends, common, uses, waiting: null);
            return true;
        }
    }

    /// <summary>Finds what is of use with the set in hand, or with another one if that is better.</summary>
    /// <returns>The other set, or null for the one in hand.</returns>
    private int? FindUsesOfBestSet(
        in DecisionContext context, UseAbilities settings, UseAbility? present, List<EntityId> enemies, Friends friends, List<Use> uses)
    {
        WorldView world = context.World;
        EntityId common = FindCommonTarget(context, settings, enemies);
        using RentedList<int> sets = new();
        if (settings.OtherSets is not null && enemies.Count > 0 && !context.KeepsItsSet)
        {
            world.FindSets(context.Actor, sets.List);
            sets.List.Remove(world.GetChosenSet(context.Actor));
        }
        if (sets.List.Count == 0)
        {
            FindUses(context, settings, enemies, friends, common, uses, waiting: null);
            return null;
        }
        // What is only not ready yet, but soon.
        using RentedList<Use> own = new();
        FindUses(context, settings, enemies, friends, common, uses, new(own.List, present, world.GetSwitchSeconds(context.Actor) + context.Period));
        own.List.AddRange(uses);
        int? best = null;
        double most = 0;
        using RentedList<Use> bestUses = new();
        foreach (int set in sets.List)
        {
            using RentedList<Use> found = new();
            world.AsIf(With(context.Actor, set), new Question(this, context with { Set = set }, settings, enemies, friends, common, found.List), static (_, question) => question.Ask());
            double weight = GetBestWeight(found.List, own.List);
            if (weight > most && weight > GetBestWeight(own.List, found.List) * (1 + settings.OtherSets!.ShareToSwitch))
            {
                (best, most) = (set, weight);
                bestUses.List.Clear();
                bestUses.List.AddRange(found.List);
            }
        }
        if (best is not null)
        {
            uses.Clear();
            uses.AddRange(bestUses.List);
        }
        return best;
    }

    // A parameter object of a question that is asked only with other sets.
    [IgnoreAllocation]
    private static AsIf With(EntityId actor, int set) => new() { Sets = [new(actor, set)] };

    // What weighs the same with both sets says nothing for either.
    private static double GetBestWeight(List<Use> uses, List<Use> others)
    {
        double most = 0;
        foreach (Use use in uses)
        {
            bool isInBoth = false;
            foreach (Use other in others)
            {
                isInBoth |= other.Ability.Id == use.Ability.Id && other.Worth.Weight == use.Worth.Weight;
            }
            most = isInBoth ? most : Math.Max(most, use.Worth.Weight);
        }
        return most;
    }

    /// <param name="Uses">Gets what would be of use but is not ready yet.</param>
    /// <param name="Present">The order that goes on, whose ability is always worth the wait.</param>
    /// <param name="Seconds">How long another one may take.</param>
    private readonly record struct Waiting(List<Use> Uses, UseAbility? Present, double Seconds)
    {
        public bool IsWorthIt(in DecisionContext context, AbilityDefinition ability) =>
            ability.Id == Present?.Ability.Id
            || (Abilities.TryGetCooldown(context.World, context.Actor, ability, out CooldownLeft left) && left.Seconds <= Seconds);
    }

    private void FindUses(
        in DecisionContext context, UseAbilities settings, List<EntityId> enemies, Friends friends, EntityId common, List<Use> uses, Waiting? waiting, bool onlyImmediate = false)
    {
        WorldView world = context.World;
        using RentedList<AbilityDefinition> known = new();
        Abilities.FindKnown(world, context.Actor, known.List);
        onlyImmediate |= settings.BetweenOrders is { } between && context.Present is null && !OrderGap.IsOpen(context, between);
        foreach (AbilityDefinition ability in known.List)
        {
            if ((onlyImmediate && !ability.IsImmediate) || !IsAmong(context, settings, ability))
            {
                continue;
            }
            using AbilityWeighing weighing = Weigh(context, settings, ability);
            if (weighing.Check() is { } refusal)
            {
                context.Note(ability, default, refusal);
                if (refusal.Kind == AbilityReasons.CoolingDown && waiting is { } wait && wait.IsWorthIt(context, ability))
                {
                    weighing.IgnoresCooldown = true;
                    if (weighing.Check() is null
                        && TryFindUse(context with { Notes = null }, ability, weighing, enemies, friends, (common, settings.SameTarget), out Use later))
                    {
                        wait.Uses.Add(later);
                    }
                }
            }
            else if (TryFindUse(context, ability, weighing, enemies, friends, (common, settings.SameTarget), out Use use))
            {
                uses.Add(use);
            }
        }
    }

    private bool IsAmong(in DecisionContext context, UseAbilities settings, AbilityDefinition ability) =>
        _brains.Autocast.Counts(context.World, context.Actor, ability, settings);

    private AbilityWeighing Weigh(in DecisionContext context, UseAbilities settings, AbilityDefinition ability)
    {
        AbilityWeighing weighing = _abilities.WeighTargets(context.World, context.Actor, ability, context.Rule);
        weighing.SaysWhy = context.IsExplaining;
        weighing.IsHostile = context.Options.IsHostile;
        weighing.InPlace = settings.InPlace;
        return weighing;
    }

    private bool TryFindUseAtBeat(in DecisionContext context, UseAbilities settings, List<EntityId> enemies, Friends friends, out Use use)
    {
        use = default;
        using RentedList<AbilityDefinition> known = new();
        Abilities.FindKnown(context.World, context.Actor, known.List);
        for (int index = known.List.Count - 1; index >= 0; index--)
        {
            if (!IsAmong(context, settings, known.List[index]))
            {
                known.List.RemoveAt(index);
            }
        }
        // A decision changes nothing, so all numbers of a beat come from the one that was drawn for it.
        double draw = context.BeatDraw!.Value;
        EntityId common = FindCommonTarget(context, settings, enemies);
        int first = (int)(RandomNumbers.Derive(draw, 0) * known.List.Count);
        using RentedList<double> priorities = new();
        for (int index = 0; index < known.List.Count; index++)
        {
            double priority = context.Options.GetPriority?.Invoke(context.World, context.Actor, known.List[index]) ?? 0;
            // What is no number marks those that were tried.
            priorities.List.Add(double.IsNaN(priority) ? 0 : priority);
        }
        for (int index = 0; index < known.List.Count; index++)
        {
            AbilityDefinition ability = TakeNext(known.List, priorities.List, first);
            using AbilityWeighing weighing = Weigh(context, settings, ability);
            if (!(RandomNumbers.Derive(draw, index + 1) < weighing.Chance))
            {
                context.Note(ability, default, NotDrawn);
            }
            else if (weighing.Check() is { } refusal)
            {
                context.Note(ability, default, refusal);
            }
            else if (TryFindUse(context, ability, weighing, enemies, friends, (common, settings.SameTarget), out use))
            {
                return true;
            }
        }
        return false;
    }

    private static AbilityDefinition TakeNext(List<AbilityDefinition> known, List<double> priorities, int first)
    {
        int best = -1;
        for (int step = 0; step < known.Count; step++)
        {
            int index = (first + step) % known.Count;
            if (!double.IsNaN(priorities[index]) && (best < 0 || priorities[index] > priorities[best]))
            {
                best = index;
            }
        }
        priorities[best] = double.NaN;
        return known[best];
    }

    private static bool IsSameAim(AbilityTarget present, AbilityTarget next) =>
        present == next || (present.Point is { } before && next.Point is { } now && Vector3.Distance(before.Position, now.Position) < LeastMoveMeters);

    // Made only for an order that is given.
    [IgnoreAllocation]
    private static UseAbility OrderOf(DefinitionReference<AbilityDefinition> ability, AbilityTarget target, bool isOnce, int? set, UseAbilities settings) =>
        new(ability, target) { IsOnce = isOnce, Set = set, InPlace = settings.InPlace, IsAutocast = settings.BetweenOrders is not null };

    // Whether one that repeats waits long enough in between that the actor decides again before the next time.
    private bool LeavesRoom(in DecisionContext context, AbilityDefinition ability)
    {
        (WorldView world, EntityId actor) = (context.World, context.Actor);
        if (_abilities.GetCooldown(world, actor, ability) is not { } cooldown || (ability.PaysAt == AbilityPayment.Start && ability.RunsIn is not null))
        {
            return false;
        }
        AbilityTimes times = _abilities.GetTimes(world, actor, ability);
        double busy = times.Lasts + times.Recovery + (ability.PaysAt == AbilityPayment.Start ? times.WindUp : 0);
        return cooldown - busy > context.Period;
    }

    private static void FindFriends(in DecisionContext context, Friends found)
    {
        List<EntityId> friends = found.Own;
        if (context.World.TryGetGroup(context.Actor, out EntityId group))
        {
            context.World.FindMembers(group, friends);
            friends.Remove(context.Actor);
        }
        friends.Insert(0, context.Actor);
        if (context.TryGetAnchor(out EntityId guarded, out _) && guarded != default && !friends.Contains(guarded))
        {
            friends.Add(guarded);
        }
        if (found.Within is { } meters)
        {
            FindOthers(context, meters, friends, found.Others);
        }
    }

    private static void FindOthers(in DecisionContext context, float meters, List<EntityId> own, List<EntityId> others)
    {
        (WorldView world, EntityId actor) = (context.World, context.Actor);
        world.FindNear(world.GetPlace(actor).Position, meters, others);
        int kept = 0;
        for (int index = 0; index < others.Count; index++)
        {
            EntityId other = others[index];
            if (!own.Contains(other) && !context.Options.IsHostile(world, actor, other) && !context.Options.IsHostile(world, other, actor))
            {
                others[kept++] = other;
            }
        }
        others.RemoveRange(kept, others.Count - kept);
    }

    // If as many attack another, it is the one of whoever joined first, so that all find the same.
    private EntityId FindCommonTarget(in DecisionContext context, UseAbilities settings, List<EntityId> enemies)
    {
        WorldView world = context.World;
        if (!(settings.SameTarget > 1) || !world.TryGetGroup(context.Actor, out EntityId group))
        {
            return default;
        }
        using RentedList<EntityId> members = new();
        world.FindMembers(group, members.List);
        using RentedList<(EntityId Target, int Count)> attacked = new();
        foreach (EntityId member in members.List)
        {
            EntityId target = _brains.FindTarget(world, member);
            if (!enemies.Contains(target))
            {
                continue;
            }
            int found = -1;
            for (int index = 0; index < attacked.List.Count; index++)
            {
                if (attacked.List[index].Target == target)
                {
                    found = index;
                    break;
                }
            }
            if (found < 0)
            {
                attacked.List.Add((target, 1));
            }
            else
            {
                attacked.List[found] = (target, attacked.List[found].Count + 1);
            }
        }
        EntityId common = default;
        int most = 0;
        foreach ((EntityId target, int count) in attacked.List)
        {
            if (count > most)
            {
                (common, most) = (target, count);
            }
        }
        return common;
    }

    private static bool TryFindUse(
        in DecisionContext context, AbilityDefinition ability, AbilityWeighing weighing, List<EntityId> enemies, Friends friends,
        (EntityId Who, double Factor) common, out Use use)
    {
        use = default;
        bool isAtSelf = ability.Ai.AimsAt == AbilityAimsAt.Self;
        bool isFirst = ability.Ai.Picks == AbilityPicks.First;
        bool fitsEnemies = false;
        for (int index = 0; index < enemies.Count && !isAtSelf && !(isFirst && use.Ability is not null); index++)
        {
            EntityId enemy = enemies[index];
            fitsEnemies |= Consider(context, ability, weighing, enemy, isEnemy: true, enemy == common.Who ? common.Factor : 1, ref use);
        }
        if (!fitsEnemies && enemies.Count == 0 && ability.Ai.If is null)
        {
            context.Note(ability, default, NoEnemy);
        }
        else if (!fitsEnemies && (isAtSelf || ability.Targets is ["self"]))
        {
            Consider(context, ability, weighing, context.Actor, isEnemy: false, factor: 1, ref use);
        }
        else if (!fitsEnemies)
        {
            if (friends.Own.Count == 0)
            {
                FindFriends(context, friends);
            }
            if (ability.Ai.Apart is not null)
            {
                weighing.KeepApartFrom(CollectionsMarshal.AsSpan(friends.Others));
            }
            foreach (EntityId friend in friends.Own)
            {
                Consider(context, ability, weighing, friend, isEnemy: false, factor: 1, ref use);
                if (isFirst && use.Ability is not null)
                {
                    return true;
                }
            }
            foreach (EntityId other in friends.Others)
            {
                Consider(context, ability, weighing, other, isEnemy: false, factor: 1, ref use, hasToBeSeen: true);
                if (isFirst && use.Ability is not null)
                {
                    return true;
                }
            }
        }
        return use.Ability is not null;
    }

    /// <summary>Takes a target if it is better than the one before.</summary>
    /// <returns>Whether the ability is for somebody like them.</returns>
    private static bool Consider(
        in DecisionContext context, AbilityDefinition ability, AbilityWeighing weighing, EntityId who, bool isEnemy, double factor, ref Use best,
        bool hasToBeSeen = false)
    {
        WorldView world = context.World;
        AbilityTarget target = ability.Ai.AimsAt == AbilityAimsAt.Self ? new(world.GetPlaceOnGround(who)) : new(who);
        Refusal? why = weighing.Check(target);
        if (why?.Kind == AbilityReasons.WrongTarget && isEnemy && ability.Targets.Contains("point"))
        {
            target = new(world.GetPlaceOnGround(who));
            why = weighing.Check(target);
        }
        if (why?.Kind == AbilityReasons.WrongTarget)
        {
            return false;
        }
        AbilityWorth worth = default;
        why ??= weighing.Weigh(target, out worth);
        worth = worth with { Weight = worth.Weight * factor };
        bool isBetter = why is null && (worth.Reached, worth.Weight).CompareTo((best.Worth.Reached, best.Worth.Weight)) > 0;
        // This costs the most, so it is asked only for whoever would be taken.
        if (isBetter && hasToBeSeen && !world.IsClear(context.Actor, who, SolidFor.Sight))
        {
            (why, isBetter) = (OutOfSight, false);
        }
        context.Note(ability, who, why, worth);
        if (isBetter)
        {
            best = new(ability, target, who, worth);
        }
        return true;
    }

    private static Use Draw(List<Use> uses, double draw)
    {
        double total = 0;
        foreach (Use use in uses)
        {
            total += use.Worth.Weight;
        }
        double left = draw * total;
        foreach (Use use in uses)
        {
            left -= use.Worth.Weight;
            if (left < 0)
            {
                return use;
            }
        }
        return uses[^1];
    }
}
