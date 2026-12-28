// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Growth;

/// <summary>Works out who earns what, for <see cref="EarnExperience"/>.</summary>
internal sealed class Earning
{
    private readonly GameAttributes _attributes;
    private readonly EarningOptions _options;
    private readonly FactNames _names;
    private readonly StateKind<Credit> _credit;
    private readonly ListKind<HarmBySide> _harm;

    public Earning(GameAttributes attributes, EarningOptions options, FactNames names, StateKind<Credit> credit, ListKind<HarmBySide> harm)
    {
        (_attributes, _options, _names, _credit, _harm) = (attributes, options, names, credit, harm);
        CreditHarm = new CreditHarmOperation(this);
        CreditHealing = new CreditHealingOperation(this);
        CreditKill = new CreditKillOperation(this);
    }

    public Operation<CreditHarm, HarmCredit> CreditHarm { get; }

    public Operation<CreditHealing, HealingCredit> CreditHealing { get; }

    public Operation<CreditKill, KillCredit> CreditKill { get; }

    /// <summary>What somebody is worth as a foe. What an ability has made is worth nothing, or it could be made and struck down without end.</summary>
    public double WorthOf(WorldView world, EntityId who) =>
        world.Exists(who) && _options.Entities.TryGet(world, who, out EntityDefinition? definition) && definition.Worth is { } worth
            && !Abilities.Abilities.TryGetOrigin(world, who, out _) && !world.IsTransient(who)
            ? Math.Max(0, CheckedAmount.Finite(Evaluate(worth, world, who)))
            : 0;

    private float Evaluate(Formula formula, WorldView world, EntityId who)
    {
        FactScope scope = FactScope.Rent(_names, world, FactNames.Owner, who);
        try
        {
            return formula.Evaluate(scope);
        }
        finally
        {
            scope.Return();
        }
    }

    /// <summary>For whom it counts what somebody does, and what it trains: for whoever has summoned them, if anybody has.</summary>
    public (EntityId Who, AttributeDefinition? Trains) FindDoer(WorldView world, EntityId source, DefinitionId ability, EntityId means)
    {
        EntityId who = source;
        bool isSummoned = false;
        if (world.Exists(who) && world.GetSideOf(who) is var side && side != who)
        {
            (who, ability, isSummoned) = (side, default, true);
        }
        while (world.Exists(who) && Abilities.Abilities.TryGetOrigin(world, who, out AbilityOrigin origin))
        {
            (who, ability, isSummoned) = (origin.User, origin.Ability, true);
        }
        DefinitionReference<AttributeDefinition>? trains = ability == default ? null : _options.Abilities.Find(ability)?.Trains;
        EntityId used = Abilities.Abilities.TryGetOrigin(world, means, out AbilityOrigin shot) && shot.Weapon != default ? shot.Weapon : means;
        if (trains is null && !isSummoned && world.Exists(used) && _options.Entities.TryGet(world, used, out EntityDefinition? weapon))
        {
            trains = weapon.Trains;
        }
        return (world.Exists(who) ? who : default, trains?.Definition);
    }

    /// <summary>The group of somebody, or they themselves, if anybody in it learns.</summary>
    public EntityId FindSide(WorldView world, EntityId who)
    {
        EntityId side = world.Exists(who) && world.TryGetGroup(who, out EntityId group) ? group : who;
        return side != default && MembersOf(world, side).Any(member => _attributes.Learns(world, member)) ? side : default;
    }

    public bool CanGain(WorldView world, EntityId who) =>
        world.Exists(who) && _attributes.Learns(world, who) && !world.IsAway(who) && _options.Life.GetCondition(world, who) != LifeCondition.Dead;

    public void Train(RuleContext rule, EntityId who, AttributeDefinition? attribute, double amount, EntityId source)
    {
        if (attribute is not null && amount > 0 && CanGain(rule.World, who))
        {
            rule.Request(_attributes.Gain, new GainExperience(who, attribute, amount) { Source = source }).MayBeRefused();
        }
    }

    public void TrainArmour(RuleContext rule, EntityId wearer, double amount, EntityId source)
    {
        List<EntityId> worn = [];
        rule.World.FindWorn(wearer, worn);
        List<AttributeDefinition> trained = [];
        IReadOnlyList<IdleItem> idle = rule.World.FindIdleItems(wearer);
        foreach (EntityId item in worn)
        {
            if (rule.World.TryGetWearer(item, out _) && !idle.Any(one => one.Item == item) && _options.Entities.TryGet(rule.World, item, out EntityDefinition? armour)
                && armour.TrainsWhenHarmed is { } trains)
            {
                trained.Add(trains.Definition);
            }
        }
        foreach (IGrouping<AttributeDefinition, AttributeDefinition> same in trained.GroupBy(static one => one))
        {
            Train(rule, wearer, same.Key, amount * same.Count() / trained.Count, source);
        }
    }

    public void ShareKill(RuleContext rule, EntityId victim, in KillCredit kill)
    {
        if (_options.ForKills is not { } id || !rule.World.TryGetTarget(victim, out TargetShape shape))
        {
            return;
        }
        WorldView world = rule.World;
        foreach ((EntityId side, double share) in kill.Shares)
        {
            List<EntityId> near = [.. MembersOf(world, side).Where(who => CanGain(world, who) && IsNear(world, who, shape.Bottom))];
            foreach (EntityId who in near)
            {
                Train(rule, who, _attributes[new(id)], kill.Worth * share / near.Count, victim);
            }
        }
    }

    public void Share(RuleContext rule, EntityId who, AttributeDefinition attribute, double amount)
    {
        WorldView world = rule.World;
        EntityId side = world.IsGroup(who) ? who : world.TryGetGroup(who, out EntityId group) ? group : who;
        List<EntityId> gaining = [.. MembersOf(world, side).Where(member => CanGain(world, member))];
        foreach (EntityId member in gaining)
        {
            Train(rule, member, attribute, amount / gaining.Count, default);
        }
    }

    private bool IsNear(WorldView world, EntityId who, Vector3 place) =>
        world.TryGetPlace(who, out NavigationPlace own) && Vector3.Distance(own.Position, place) <= _options.ShareWithin;

    private static List<EntityId> MembersOf(WorldView world, EntityId side)
    {
        if (!world.Exists(side))
        {
            return [];
        }
        if (!world.IsGroup(side))
        {
            return [side];
        }
        List<EntityId> members = [];
        world.FindMembers(side, members);
        return members;
    }

    private Credit Get(WorldView world, EntityId who) => world.TryGet(who, _credit, out Credit credit) ? credit : default;

    private sealed class CreditHarmOperation(Earning earning) : Operation<CreditHarm, HarmCredit>
    {
        private readonly Earning _earning = earning;

        protected internal override void Describe(in CreditHarm request, OperationScope scope)
        {
            scope.AddTarget(request.Victim);
            scope.AllowChange(request.Victim, _earning._credit);
            scope.AllowChange(request.Victim, _earning._harm);
            if (request.Doer != default)
            {
                scope.AddTarget(request.Doer);
                scope.AllowChange(request.Doer, _earning._credit);
            }
        }

        protected internal override bool CanBeReplaced(in HarmCredit outcome) => false;

        protected internal override HarmCredit Resolve(in CreditHarm request, OperationRolls rolls)
        {
            WorldView world = rolls.World;
            (Credit victim, Credit doer) = (_earning.Get(world, request.Victim), request.Doer == default ? default : _earning.Get(world, request.Doer));
            double full = world.GetMaximum(request.Victim, _earning._options.Life);
            double part = full > 0 ? request.Lost / full : 0;
            double byHarm = Math.Min(part, 1 - victim.ByHarm);
            double byBlows = Math.Min(part, 1 - doer.ByBlows);
            double worthOfVictim = _earning.WorthOf(world, request.Victim);
            double worthOfDoer = _earning._attributes.Learns(world, request.Victim) ? _earning.WorthOf(world, request.Doer) : 0;
            double forVictim = worthOfDoer * byBlows;
            return new(request.Learner == default ? 0 : worthOfVictim * byHarm, forVictim)
            {
                OfVictim = victim with
                {
                    ByHarm = request.Learner == default || worthOfVictim == 0 ? victim.ByHarm : victim.ByHarm + byHarm,
                    LostLife = victim.LostLife + (forVictim > 0 ? request.Lost : 0),
                    LostWorth = victim.LostWorth + forVictim,
                },
                OfDoer = worthOfDoer > 0 ? doer with { ByBlows = doer.ByBlows + byBlows } : doer,
            };
        }

        protected internal override void Apply(in CreditHarm request, in HarmCredit outcome, OperationChanges changes)
        {
            changes.Set(request.Victim, _earning._credit, outcome.OfVictim);
            if (request.Doer != default && request.Doer != request.Victim)
            {
                changes.Set(request.Doer, _earning._credit, outcome.OfDoer);
            }
            if (request.Side == default)
            {
                return;
            }
            List<HarmBySide> sides = [];
            changes.World.GetList(request.Victim, _earning._harm, sides);
            WeakId side = new(request.Side);
            int index = IndexOf(sides, side);
            if (index < 0)
            {
                sides.Add(new(side, request.Lost));
            }
            else
            {
                sides[index] = new(side, sides[index].Harm + request.Lost);
            }
            changes.SetList<HarmBySide>(request.Victim, _earning._harm, [.. sides]);
        }

        protected internal override void Tell(in CreditHarm request, in HarmCredit outcome, OperationEvents events) => events.Tell(outcome);
    }

    private static int IndexOf(List<HarmBySide> sides, WeakId side)
    {
        for (int index = 0; index < sides.Count; index++)
        {
            if (sides[index].Side == side)
            {
                return index;
            }
        }
        return -1;
    }

    private sealed class CreditHealingOperation(Earning earning) : Operation<CreditHealing, HealingCredit>
    {
        private readonly Earning _earning = earning;

        protected internal override void Describe(in CreditHealing request, OperationScope scope)
        {
            scope.AddTarget(request.Target);
            scope.AllowChange(request.Target, _earning._credit);
        }

        protected internal override bool CanBeReplaced(in HealingCredit outcome) => false;

        protected internal override HealingCredit Resolve(in CreditHealing request, OperationRolls rolls)
        {
            Credit credit = _earning.Get(rolls.World, request.Target);
            if (credit.LostLife <= 0)
            {
                return new(0) { OfTarget = credit };
            }
            double part = Math.Min(1, request.Gained / credit.LostLife);
            double worth = credit.LostWorth * part;
            return new(worth)
            {
                OfTarget = part == 1 ? credit with { LostLife = 0, LostWorth = 0 }
                    : credit with { LostLife = credit.LostLife - request.Gained, LostWorth = credit.LostWorth - worth },
            };
        }

        protected internal override void Apply(in CreditHealing request, in HealingCredit outcome, OperationChanges changes) =>
            changes.Set(request.Target, _earning._credit, outcome.OfTarget);

        protected internal override void Tell(in CreditHealing request, in HealingCredit outcome, OperationEvents events) => events.Tell(outcome);
    }

    private sealed class CreditKillOperation(Earning earning) : Operation<CreditKill, KillCredit>
    {
        private static readonly Refusal IsPaid = new("its death was paid already") { Kind = new("ore:paid-already") };

        private readonly Earning _earning = earning;

        protected internal override bool IsOftenRefused => true;

        protected internal override void Describe(in CreditKill request, OperationScope scope)
        {
            scope.AddTarget(request.Victim);
            scope.AllowChange(request.Victim, _earning._credit);
        }

        protected internal override Refusal? Check(in CreditKill request, WorldView world) => _earning.Get(world, request.Victim).IsKilled ? IsPaid : null;

        protected internal override bool CanBeReplaced(in KillCredit outcome) => false;

        protected internal override KillCredit Resolve(in CreditKill request, OperationRolls rolls)
        {
            WorldView world = rolls.World;
            List<HarmBySide> harm = [];
            world.GetList(request.Victim, _earning._harm, harm);
            return new(_earning.WorthOf(world, request.Victim), SharesOf(world, harm, request.Side));
        }

        // Once for each kill.
        [IgnoreAllocation]
        private static ImmutableArray<(EntityId, double)> SharesOf(WorldView world, List<HarmBySide> harm, EntityId side)
        {
            double all = harm.Sum(static one => one.Harm);
            return all > 0
                ? [.. harm.Select(one => (world.TryResolve(one.Side, out EntityId side) ? side : default, one.Harm / all))]
                : side == default ? [] : [(side, 1)];
        }

        protected internal override void Apply(in CreditKill request, in KillCredit outcome, OperationChanges changes) =>
            changes.Set(request.Victim, _earning._credit, _earning.Get(changes.World, request.Victim) with { IsKilled = true });

        protected internal override void Tell(in CreditKill request, in KillCredit outcome, OperationEvents events) => events.Tell(outcome);
    }
}
