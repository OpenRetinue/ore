// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Reads rules, their timers and the line of orders, and checks what would be attached.</content>
public sealed partial class WorldView
{
    /// <summary>The seconds until a use of a rule ends by itself, or infinity if it is endless.</summary>
    /// <exception cref="InvalidOperationException">It is not a rule.</exception>
    public float GetTimeLeft(EntityId rule)
    {
        ThrowIfNoRule(rule);
        return _runner.GetTimeLeft(rule);
    }

    /// <summary>Who attached a use of a rule. They may be gone, and it is the default for nobody.</summary>
    /// <exception cref="InvalidOperationException">It is not a rule.</exception>
    public EntityId GetSource(EntityId rule)
    {
        ThrowIfNoRule(rule);
        return _runner.SourceOf(rule);
    }

    /// <summary>Which rule attached a use of a rule, or created its owner with it. It may have ended, and it is the default for one
    /// that the game attached.</summary>
    /// <exception cref="InvalidOperationException">It is not a rule.</exception>
    public EntityId GetAttachedBy(EntityId rule)
    {
        ThrowIfNoRule(rule);
        return _runner.AttachedBy(rule);
    }

    /// <summary>Who gives an order that somebody is asked about, such as in a <see cref="HoldExemption"/>: the rule that attaches it, or what that one is a part of, see <see cref="IPartOfGiver"/>. Two orders of
    /// one scene have the same giver, whichever of its lines gave them. It is the default for an order of a player or the game.</summary>
    public EntityId GetOrderGiver(in Attach order) => _runner.GiverOf(order);

    /// <summary>The same for an order that is there.</summary>
    /// <exception cref="InvalidOperationException">It is not a rule.</exception>
    public EntityId GetOrderGiver(EntityId order) => _runner.GiverOf(GetAttachedBy(order));

    /// <summary>The ability that a use of a rule comes from: the one that attached it, as <see cref="Attach.Ability"/>, or that of the rule that attached it. The default for none.</summary>
    /// <exception cref="InvalidOperationException">It is not a rule.</exception>
    public DefinitionId GetAbility(EntityId rule)
    {
        ThrowIfNoRule(rule);
        return _runner.AbilityOf(rule);
    }

    /// <summary>The parameters of a use of a rule, also while it sleeps.</summary>
    /// <exception cref="InvalidOperationException">It is not a rule.</exception>
    public RuleParameters GetParameters(EntityId rule)
    {
        ThrowIfNoRule(rule);
        return _runner.ParametersOf(rule);
    }

    /// <summary>The name that the rule of a use was registered with, such as the one that content refers to it by.</summary>
    /// <exception cref="InvalidOperationException">It is not a rule.</exception>
    public string GetRuleName(EntityId rule)
    {
        ThrowIfNoRule(rule);
        return _runner.RuleNameOf(rule);
    }

    /// <summary>The state of a use of a rule, also while it sleeps, if it has one of this type.</summary>
    /// <exception cref="InvalidOperationException">It is not a rule.</exception>
    public bool TryGetState<TState>(EntityId rule, out TState state)
        where TState : struct
    {
        ThrowIfNoRule(rule);
        return _runner.TryGetState(rule, out state);
    }

    /// <summary>The parameters of the first use of a rule that is attached to an entity, also if it sleeps, or null if there is none. It is for a rule of which an
    /// entity has one, such as what makes a thing usable. For several there is <see cref="FindRules(EntityId, List{EntityId})"/>.</summary>
    /// <param name="owner">What the rule is attached to.</param>
    /// <param name="alsoIdle">Whether to find one that <see cref="IsIdle"/> too, such as for what is kept of a thing while its rule does nothing.</param>
    /// <typeparam name="TParameters">The parameters of the rule.</typeparam>
    public TParameters? FindParameters<TParameters>(EntityId owner, bool alsoIdle = true)
        where TParameters : RuleParameters => TryFindRule(owner, out _, out TParameters? parameters, alsoIdle) ? parameters : null;

    /// <summary>Finds what <see cref="FindParameters{TParameters}"/> does, with the use itself, such as to read its state or to end it.</summary>
    /// <param name="owner">What the rule is attached to.</param>
    /// <param name="rule">The use, or the default if there is none.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <param name="alsoIdle">Whether to find one that <see cref="IsIdle"/> too. One that sleeps for another reason, such as since its owner is dead, is found in any case.</param>
    /// <typeparam name="TParameters">The parameters of the rule.</typeparam>
    [NoAllocation]
    public bool TryFindRule<TParameters>(EntityId owner, out EntityId rule, [NotNullWhen(true)] out TParameters? parameters, bool alsoIdle = true)
        where TParameters : RuleParameters => _runner.TryFindRule(owner, out rule, out parameters, alsoIdle);

    /// <summary>Takes down what lasts of an entity and is not as new, before it leaves the world for a while. What lasts, <see cref="StateKind.IsLasting"/>
    /// and <see cref="Rule{TParameters}.IsLasting"/> say. <see cref="NewEntity.Record"/> lays it over a new one. What it holds is not in it.</summary>
    /// <returns>The record, or null if nothing that lasts is different from a new one.</returns>
    /// <param name="entity">The entity.</param>
    /// <param name="asNew">What content makes of its kind, and will make again. What it has of that is not taken as added, and what it has lost of it stays
    /// lost.</param>
    /// <param name="withAmounts">Whether its life and other amounts last, as those of a member of a party. Without them a new one begins whole and alive.</param>
    /// <exception cref="InvalidOperationException">It does not exist.</exception>
    public EntityRecord? TakeRecord(EntityId entity, NewEntity asNew, bool withAmounts = true)
    {
        ArgumentNullException.ThrowIfNull(asNew);
        return Exists(entity) ? _runner.TakeRecord(entity, asNew, withAmounts) : throw new InvalidOperationException($"{entity} does not exist.");
    }

    /// <summary>Finds all rules that are attached to an entity, also those that sleep, in the order of attachment.</summary>
    /// <param name="owner">What they are attached to.</param>
    /// <param name="found">Gets the uses in place of what it has.</param>
    [NoAllocation]
    public void FindRules(EntityId owner, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.FindRules(owner, found);
    }

    /// <summary>Finds the rules of a kind that act for somebody: their own first, and those of what they wear. One that sleeps, such as of an
    /// item whose needs fail, is not among them. A mechanism whose rules can come from items too, such as what somebody can do, reads them with this.</summary>
    /// <param name="actor">Whom they act for.</param>
    /// <param name="found">Gets them in place of what it has, with what each is attached to.</param>
    /// <typeparam name="TParameters">The parameters of the rule.</typeparam>
    public void FindActing<TParameters>(EntityId actor, List<(EntityId Rule, EntityId Owner, TParameters Parameters)> found)
        where TParameters : RuleParameters
    {
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<EntityId> owners = new();
        FindWorn(actor, owners.List);
        // What an item wears, such as a gem in a sword, acts for the wearer too.
        foreach (EntityId item in ItemsInUse(actor))
        {
            if (!owners.List.Contains(item))
            {
                owners.List.Add(item);
            }
        }
        using RentedList<EntityId> rules = new();
        for (int index = -1; index < owners.List.Count; index++)
        {
            EntityId owner = index < 0 ? actor : owners.List[index];
            FindRules(owner, rules.List);
            foreach (EntityId rule in rules.List)
            {
                if (IsAwake(rule) && GetParameters(rule) is TParameters parameters)
                {
                    found.Add((rule, owner, parameters));
                }
            }
        }
    }

    /// <summary>Finds all uses of a rule in the world, also those that sleep, in the order of attachment. It looks through every rule that is attached to anything, so
    /// it is not for each step.</summary>
    /// <param name="found">Gets the uses in place of what it has.</param>
    /// <typeparam name="TParameters">The parameters of the rule.</typeparam>
    public void FindRules<TParameters>(List<EntityId> found)
        where TParameters : RuleParameters
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.FindRules<TParameters>(found);
    }

    /// <summary>Finds what <see cref="GetAttachedBy"/> says of a rule the other way round: the rules that it attached, and those of what it created, also those that
    /// sleep, in the order of attachment.</summary>
    /// <param name="by">The rule that attached them. It may have ended.</param>
    /// <param name="found">Gets the uses in place of what it has.</param>
    [NoAllocation]
    public void FindRulesAttachedBy(EntityId by, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.FindRulesAttachedBy(by, found);
    }

    /// <summary>Finds the uses in a stack of an owner, also those that sleep. Those in a line come in their sequence, the present one
    /// first, and others in the order of attachment.</summary>
    /// <param name="owner">What they are attached to.</param>
    /// <param name="stack">The stack. If each source has its own, those of all sources are found.</param>
    /// <param name="found">Gets the uses in place of what it has.</param>
    [NoAllocation]
    public void FindStack(EntityId owner, StackId stack, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.FindStack(owner, stack, found);
    }

    /// <summary>The stack into which a rule with these parameters would go, or null for none.</summary>
    internal StackId? FindStackFor(RuleParameters parameters) => _runner.FindStackFor(parameters);

    /// <summary>The seconds that a timer of a rule has run, without the time asleep unless it counts on then, or null if it does not run. Such as to show how far something has come that
    /// the rule does over time.</summary>
    /// <param name="rule">A use of a rule that reacts to such timers.</param>
    /// <param name="timer">The timer, as the rule started it.</param>
    /// <exception cref="InvalidOperationException">It is not a rule, or one that reacts to no such timer.</exception>
    public double? GetSecondsOfTimer<TTimer>(EntityId rule, TTimer timer)
        where TTimer : struct, Enum
    {
        ThrowIfNoRule(rule);
        return _runner.GetSecondsOfTimer(rule, _runner.NameOfTimer(rule, timer));
    }

    /// <summary>Whether an order waits as a step behind others and has not begun, see <see cref="Placing.AsStep"/>.</summary>
    [NoAllocation]
    public bool IsWaitingStep(EntityId order) => Exists(order) && _runner.IsWaitingStep(order);

    /// <summary>Why a step would be refused if its turn came now, or null.</summary>
    internal Refusal? CheckTurn(EntityId step) => _runner.CheckTurn(step);

    /// <summary>What an order says of itself, or null if its rule is no <see cref="IPreviewStep{TParameters}"/>.</summary>
    internal StepOutline? PreviewStep(EntityId order)
    {
        StepOutline? told = _runner.PreviewStep(order);
        if (told is not { Walk: { } walk } outline || _runner.Store.Entries(order, _runner.Schema.KeptGoals).Count == 0)
        {
            return told;
        }
        using RentedList<NavigationPlace> goals = new();
        FindGoals(order, walk, goals.List);
        return outline with { Walk = new Walk(CollectionsMarshal.AsSpan(goals.List), walk.Speed, walk.Range) };
    }

    /// <summary>Whether a use of a rule exists and does not sleep.</summary>
    public bool IsAwake(EntityId rule) => _runner.IsAwakeAsIf(rule);

    /// <summary>What somebody does now, such as a swing, or the default. One that waits in its line sleeps.</summary>
    [NoAllocation]
    internal EntityId FindAction(EntityId owner)
    {
        using RentedList<EntityId> rules = new();
        FindRules(owner, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (_runner.IsAction(GetParameters(rule)) && IsAwake(rule))
            {
                return rule;
            }
        }
        return default;
    }

    /// <summary>Whether a use of a rule does nothing since its <see cref="RuleParameters.While"/> fails, or since its owner has no rank of the skill that gives it.</summary>
    /// <exception cref="InvalidOperationException">It is not a rule.</exception>
    public bool IsIdle(EntityId rule)
    {
        ThrowIfNoRule(rule);
        return _runner.IsIdle(rule);
    }

    /// <summary>Why a rule could not be attached now, or null, such as for an operation that refuses a spell before it is paid.</summary>
    /// <param name="attach">What would be attached. Without <see cref="Attach.Source"/> it is for nobody, since it is not known who
    /// asks, and <see cref="Attach.Lasts"/> has to be <see cref="Lasts.ByItself"/>.</param>
    /// <exception cref="ArgumentException">No rule has such parameters, the owner is a rule or the default, the duration is not a
    /// number, or it is to end with a rule.</exception>
    public Refusal? Check(in Attach attach) => _runner.CheckOnly(attach);

    /// <summary>Why an operation would be refused now, or null, as <see cref="World.Check{TRequest, TOutcome}"/> says it, such as for an order of a player.</summary>
    /// <exception cref="ArgumentException">As for <see cref="World.Request"/>.</exception>
    public Refusal? Check<TRequest, TOutcome>(Operation<TRequest, TOutcome> operation, in TRequest request)
        where TRequest : struct
        where TOutcome : struct => _runner.Check(operation, request);

    /// <summary>Whether something that is only about abilities with some marks, or about all but those with others, is about an ability.</summary>
    /// <param name="ability">The ability, or the default for none, such as for the blow of a trap. That has no marks.</param>
    /// <param name="marks">The marks of which it needs one, or empty if it needs none.</param>
    /// <param name="exceptMarks">The marks of which it may have none.</param>
    public bool AbilityFitsMarks(DefinitionId ability, IReadOnlyList<DefinitionId> marks, IReadOnlyList<DefinitionId> exceptMarks)
    {
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(exceptMarks);
        return (marks.Count == 0 || _runner.AbilityHasAnyMark(ability, marks)) && !(exceptMarks.Count > 0 && _runner.AbilityHasAnyMark(ability, exceptMarks));
    }

    /// <summary>What a use of a rule is attached to, such as for one that <see cref="FindRules{TParameters}(List{EntityId})"/> found.</summary>
    /// <exception cref="InvalidOperationException">It is not a rule.</exception>
    public EntityId GetOwner(EntityId rule)
    {
        ThrowIfNoRule(rule);
        return _runner.OwnerOf(rule);
    }

    /// <summary>Whether a rule of an item comes from a step of its item set. It is one of the wearer then, and the item only carries it.</summary>
    /// <exception cref="InvalidOperationException">It is not a rule.</exception>
    public bool IsOfItemSet(EntityId rule)
    {
        ThrowIfNoRule(rule);
        return _runner.IsOfStep(rule);
    }

    /// <summary>What gave a rule, such as a skill or a modifier of its item, or the default.</summary>
    internal DefinitionId GetGiver(EntityId rule) => TryGet(rule, _runner.GivenByKind, out DefinitionId giver) ? giver : default;

    internal EntityId ActsForOf(EntityId rule) => _runner.ActsForOf(rule);

    internal Refusal? CheckAttach(in Attach attach) => _runner.CheckAttachToLand(attach);

    internal Refusal? TakeRefusalOfNew(EntityId entity) => _runner.TakeRefusalOfNew(entity);

    internal StackPlan? PlanStack(in Attach attach) => _runner.PlanStackAfterCheck(attach);

    /// <summary>Whether something is a use of a rule, such as an order. It may have ended.</summary>
    public bool IsRule(EntityId entity) => _runner.IsRule(entity);

    private void ThrowIfNoRule(EntityId entity)
    {
        if (!IsRule(entity))
        {
            throw new InvalidOperationException($"{entity} is not a rule.");
        }
    }
}
