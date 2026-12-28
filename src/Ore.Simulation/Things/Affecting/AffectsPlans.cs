// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Things.Affecting;

/// <summary>Reads what each <see cref="Affects"/> of a game does, and whom it reaches.</summary>
internal sealed class AffectsPlans(GameSetup setup) : IActionGiver
{
    private static readonly string[] Anybody = [AbilityPlan.Anybody];
    private static readonly string[] Roles = [Affects.Target, Affects.Volume, Affects.Maker];

    private readonly GameSetup _setup = setup;
    private readonly ConditionalWeakTable<Affects, AffectsPlan> _plans = [];

    // Once for each that content gives, and for each that comes from a save.
    [IgnoreAllocation]
    public AffectsPlan Of(Affects affects)
    {
        if (!_plans.TryGetValue(affects, out AffectsPlan? plan))
        {
            plan = new([.. affects.Do.Select(action => new PlannedAction(action, _setup.Facts, _setup.Commands, _setup.Levels))]);
            _plans.AddOrUpdate(affects, plan);
        }
        return plan;
    }

    public string? FindFault(Affects affects)
    {
        if (affects.Do.Count == 0)
        {
            return "'do' has one action or more";
        }
        if (affects.Every is { } every && !(every > 0 && float.IsFinite(every)))
        {
            return "'every' is above 0";
        }
        if (affects.In is [])
        {
            return "it acts in no position";
        }
        if (affects.Counts is { } counts)
        {
            if (counts.Count == 0)
            {
                return "'counts' names somebody";
            }
            if (_setup.Abilities is null)
            {
                return "'counts' needs AddAbilities, which the game has not called";
            }
            if (counts.FirstOrDefault(kind => !_setup.Abilities.IsKind(kind)) is { } unknown)
            {
                return _setup.Abilities.NameKinds(unknown);
            }
        }
        IReadOnlyList<PlannedAction> actions = Of(affects).Actions;
        for (int index = 0; index < actions.Count; index++)
        {
            string? fault = actions[index].FindFault()
                ?? (actions[index].Roles.FirstOrDefault(static role => !Roles.Contains(role)) is { } other
                    ? $"'{other}' is nobody here. There are {string.Join(", ", Roles)}." : null);
            if (fault is not null)
            {
                return $"do[{index}]: {fault}";
            }
        }
        return null;
    }

    /// <summary>Whether somebody inside is reached.</summary>
    public bool Reaches(WorldView world, Affects affects, EntityId maker, EntityId who) =>
        !world.IsAway(who) && _setup.Abilities?.Fits(world, maker, who, affects.Counts ?? Anybody) != false;

    /// <summary>Does one of the actions for somebody.</summary>
    [IgnoreAllocation]
    public void Start(RuleContext rule, PlannedAction action, EntityId volume, EntityId maker, EntityId who)
    {
        WorldView world = rule.World;
        DefinitionId ability = Abilities.Abilities.TryGetOrigin(world, volume, out AbilityOrigin origin) ? origin.Ability : default;
        // Any other command may hold the scope for its callbacks, so that is made and not rented.
        bool isRented = action.Command is { KeepsNothing: true };
        FactScope scope = isRented
            ? maker == default
                ? FactScope.Rent(_setup.Facts, world, Affects.Volume, volume, Affects.Target, who)
                : FactScope.Rent(_setup.Facts, world, (Affects.Volume, volume), (Affects.Target, who), (Affects.Maker, maker))
            : maker == default
                ? new(_setup.Facts, world, (Affects.Volume, volume), (Affects.Target, who))
                : new(_setup.Facts, world, (Affects.Volume, volume), (Affects.Target, who), (Affects.Maker, maker));
        try
        {
            action.Start(rule, scope, maker, this, maker == default ? null : new CommandSetting { Source = maker, Ability = ability }, ability: ability);
        }
        finally
        {
            if (isRented)
            {
                scope.Return();
            }
        }
    }

    public void Follow<TOutcome>(Request<TOutcome> request)
        where TOutcome : struct => request.MayBeRefused();

    public void FollowRule(RuleContext rule, in Attach attach) => rule.Attach(attach, out _).MayBeRefused();

    [IgnoreAllocation]
    public void Report(RuleContext rule, Refusal why)
    {
        if (why.IsMistake)
        {
            rule.ReportError($"Something that a volume does was refused: {why.Reason}.");
        }
    }
}
