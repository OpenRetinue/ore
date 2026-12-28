// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Statuses;

/// <summary>A status that somebody has.</summary>
/// <param name="Use">The use of the rule <c>statuses:active</c>.</param>
/// <param name="Definition">The status.</param>
/// <param name="Source">Who gave it, or the default for nobody. They may be gone.</param>
/// <param name="TimeLeft">The seconds until it ends, or infinity.</param>
/// <param name="Seconds">Its whole time in seconds, or infinity.</param>
public readonly record struct PresentStatus(EntityId Use, StatusDefinition Definition, EntityId Source, float TimeLeft, float Seconds)
{
    /// <summary>The share of its time that is left, from 1 to 0, such as for a ring around its icon. It is 1 for one without an end.</summary>
    public float ShareLeft => float.IsFinite(TimeLeft) && float.IsFinite(Seconds) ? Math.Clamp(TimeLeft / Seconds, 0, 1) : 1;
}

/// <summary>One way in which a status changes an attribute, for a tooltip.</summary>
/// <param name="Attribute">The attribute.</param>
/// <param name="Stage">What the amount does, such as <see cref="ContributionStage.Scale"/> for a share.</param>
/// <param name="Amount">The number as it is now.</param>
public readonly record struct StatusChange(AttributeDefinition Attribute, ContributionStage Stage, double Amount);

/// <summary>A dose that a status gives, for a tooltip.</summary>
/// <param name="Dose">What it is: <see cref="HarmOverTime"/> with its kind, or <see cref="HealOverTime"/>, and the seconds between two beats.</param>
/// <param name="Amount">How much it does at each beat, with what the source adds, before any resistance.</param>
public readonly record struct StatusDose(OverTime Dose, double Amount);

/// <summary>The statuses of a game, from <see cref="StatusRules.AddStatuses"/>.</summary>
public sealed class GameStatuses
{
    private static readonly Func<DefinitionId, StackId> StackOfKind = NameStack;

    private readonly FactNames _names;
    private readonly DefinitionCatalog<StatusDefinition> _definitions;
    private readonly ConcurrentDictionary<DefinitionId, StackId> _stacks = [];

    internal GameStatuses(FactNames names, DefinitionCatalog<StatusDefinition> definitions) => (_names, _definitions) = (names, definitions);

    /// <summary>All statuses of the content.</summary>
    public IEnumerable<StatusDefinition> All => _definitions.All;

    /// <summary>A status by its id.</summary>
    /// <exception cref="KeyNotFoundException">There is none.</exception>
    public StatusDefinition this[DefinitionId id] => _definitions[id];

    /// <summary>Ends a status, or all of a kind.</summary>
    public TellOperation<EndStatus> End { get; } = new(static end => end.Who);

    internal TellOperation<StatusBegan> TellBegan { get; } = new(static began => began.Who);

    internal TellOperation<StatusRenewed> TellRenewed { get; } = new(static renewed => renewed.Who);

    internal TellOperation<StatusEnded> TellEnded { get; } = new(static ended => ended.Who);

    /// <summary>Finds the statuses that somebody has, in the order in which they began.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Whose.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public static void Find(WorldView world, EntityId who, List<PresentStatus> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<EntityId> rules = new();
        world.FindRules(who, rules.List);
        foreach (EntityId use in rules.List)
        {
            if (world.GetParameters(use) is ActiveStatus active)
            {
                float seconds = world.TryGetState(use, out ActiveStatusState state) && state.Seconds is { } whole ? whole : float.PositiveInfinity;
                found.Add(new(use, active.Status.Definition, world.GetSource(use), world.GetTimeLeft(use), seconds));
            }
        }
    }

    /// <summary>Whether somebody has a status.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Who.</param>
    /// <param name="statusOrKind">The id of a status, or a kind of them.</param>
    public static bool Has(WorldView world, EntityId who, DefinitionId statusOrKind) => Has(world, who, statusOrKind, giver: null);

    /// <param name="world">The world.</param>
    /// <param name="who">Who.</param>
    /// <param name="statusOrKind">The id of a status, or a kind of them.</param>
    /// <param name="giver">Who has to have given it, or null for anybody.</param>
    public static bool Has(WorldView world, EntityId who, DefinitionId statusOrKind, EntityId? giver)
    {
        ArgumentNullException.ThrowIfNull(world);
        using RentedList<EntityId> rules = new();
        world.FindRules(who, rules.List);
        foreach (EntityId use in rules.List)
        {
            if (world.GetParameters(use) is ActiveStatus active && active.Status.Definition.Is(statusOrKind) && (giver is null || world.GetSource(use) == giver))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The seconds until somebody no longer has a status: of several the longest time left, infinity for one without an end, and 0 if they have none.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Who.</param>
    /// <param name="statusOrKind">The id of a status, or a kind of them.</param>
    public static float GetSecondsLeft(WorldView world, EntityId who, DefinitionId statusOrKind)
    {
        ArgumentNullException.ThrowIfNull(world);
        float most = 0;
        using RentedList<EntityId> rules = new();
        world.FindRules(who, rules.List);
        foreach (EntityId use in rules.List)
        {
            if (world.GetParameters(use) is ActiveStatus active && active.Status.Definition.Is(statusOrKind))
            {
                most = Math.Max(most, world.GetTimeLeft(use));
            }
        }
        return most;
    }

    /// <summary>Finds how a status changes attributes now, in the order of its definition.</summary>
    /// <param name="world">The world.</param>
    /// <param name="use">The use of its rule, from <see cref="PresentStatus.Use"/> or an event.</param>
    /// <param name="found">Gets the changes in place of what it has.</param>
    public void FindChanges(WorldView world, EntityId use, List<StatusChange> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<EntityId> given = new();
        world.FindRulesAttachedBy(use, given.List);
        foreach (EntityId rule in given.List)
        {
            if (world.GetParameters(rule) is not AttributeChange change)
            {
                continue;
            }
            FactScope scope = FactScope.Rent(_names, world, FactNames.Owner, world.GetOwner(rule));
            scope.Rule = rule;
            Add(change.Add, ContributionStage.Add);
            Add(change.Share, ContributionStage.Scale);
            Add(change.Factor, ContributionStage.Multiply);
            Add(change.AtLeast, ContributionStage.AtLeast);
            Add(change.AtMost, ContributionStage.AtMost);
            Add(change.Set, ContributionStage.Set);
            scope.Return();

            void Add(Formula? formula, ContributionStage stage)
            {
                if (formula is not null)
                {
                    found.Add(new(change.Of.Definition, stage, formula.Evaluate(scope)));
                }
            }
        }
    }

    /// <summary>Finds the doses that a status gives, such as the harm of a poison, in the order of its definition.</summary>
    /// <param name="world">The world.</param>
    /// <param name="use">The use of its rule, from <see cref="PresentStatus.Use"/> or an event.</param>
    /// <param name="found">Gets the doses in place of what it has.</param>
    public static void FindDoses(WorldView world, EntityId use, List<StatusDose> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<EntityId> given = new();
        world.FindRulesAttachedBy(use, given.List);
        foreach (EntityId rule in given.List)
        {
            if (world.GetParameters(rule) is OverTime dose && world.TryGetState(rule, out OverTimeState state))
            {
                found.Add(new(dose, state.Amount));
            }
        }
    }

    internal StackId StackOf(StatusDefinition status) => _stacks.GetOrAdd(status.KindOrId, StackOfKind);

    internal static float Read(FactScope scope, DefinitionId value)
    {
        if (scope.About is StatusNumbers numbers)
        {
            return numbers.Read(value);
        }
        WorldView world = scope.World;
        EntityId use = scope.Rule == default ? default : world.GetAttachedBy(scope.Rule);
        return use != default && world.TryGetState(use, out ActiveStatusState state) && world.GetParameters(use) is ActiveStatus active
            ? StatusNumbers.Find(active.Status.Definition, state.Values ?? [], value)
            : throw new InvalidOperationException($"'value({value})' reads a number of a status, so only what the status gives can read it.");
    }

    // Once for each kind.
    [IgnoreAllocation]
    private static StackId NameStack(DefinitionId kind) => new($"statuses:kind:{kind}");
}
