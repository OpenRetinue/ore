// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>Gives its owner what they held when their record was taken, and ends.</summary>
/// <param name="Held">What they held.</param>
/// <param name="SecondsSince">As <see cref="NewEntity.SecondsSinceRecord"/>.</param>
internal sealed record HoldAgain(IReadOnlyList<HeldRecord> Held, double SecondsSince) : RuleParameters
{
    public HoldAgainWhen When { get; init; }
}

internal enum HoldAgainWhen
{
    AtOnce,

    /// <summary>It had no room, and there was no ground beside its owner. A record of the owner has it as something that they hold.</summary>
    OnceSomewhere,

    /// <summary>Its owner is somewhere now.</summary>
    Somewhere,
}

/// <summary>Where an item is tried, one after the other.</summary>
internal enum HoldAttempt
{
    AsBefore,
    Carried,
    OnGround,
}

/// <summary>A use of the rule has given its owner the items of one attempt, except those that were refused.</summary>
internal readonly record struct HeldAgain(EntityId Owner, EntityId By, IReadOnlyList<(int Index, EntityId Item)> Tried, HoldAttempt Attempt);

internal sealed class HoldAgainRule(EntityDefinitions definitions, TellOperation<HeldAgain> given) : Rule<HoldAgain>, IReactTo<Attached>, IReactTo<HeldAgain>, IReactTo<BodyPut>, IReactTo<Returned>
{
    private readonly EntityDefinitions _definitions = definitions;
    private readonly TellOperation<HeldAgain> _given = given;

    // The dead have their things too, and so has whoever is away.
    protected internal override SleepReasons GetStaysAwakeWhile(HoldAgain parameters) =>
        SleepReasons.OwnerDead | SleepReasons.OwnerAway | SleepReasons.OwnerHeld | SleepReasons.NotInUse | SleepReasons.NeedFails;

    // Once, when something is made again. What found no place is tried anew only after all others had their own.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        HoldAgain again = Parameters(rule);
        if (again.When != HoldAgainWhen.OnceSomewhere)
        {
            Give(rule, Enumerable.Range(0, again.Held.Count), again.When == HoldAgainWhen.AtOnce ? HoldAttempt.AsBefore : HoldAttempt.Carried);
        }
    }

    public void React(RuleContext rule, in BodyPut happened)
    {
        // Whoever is away is told when they return.
        if (!rule.World.IsAway(rule.Owner))
        {
            TryAnew(rule);
        }
    }

    public void React(RuleContext rule, in Returned happened) => TryAnew(rule);

    // By another use of the rule, so that a second event before the items are there does not give them twice.
    [IgnoreAllocation]
    private static void TryAnew(RuleContext rule)
    {
        if (Parameters(rule).When == HoldAgainWhen.OnceSomewhere)
        {
            rule.Attach(rule.Owner, Parameters(rule) with { When = HoldAgainWhen.Somewhere }, Lasts.ByItself);
            rule.End();
        }
    }

    [IgnoreAllocation]
    public void React(RuleContext rule, in HeldAgain happened)
    {
        if (happened.By != rule.Id)
        {
            return;
        }
        // One that was used up at once can still be read, and one that was refused has never been there.
        WorldView world = rule.World;
        int[] refused = [.. happened.Tried.Where(one => !_definitions.TryGet(world, one.Item, out EntityDefinition? _)).Select(static one => one.Index)];
        if (refused.Length > 0)
        {
            Give(rule, refused, happened.Attempt + 1);
        }
        else
        {
            rule.End();
        }
    }

    [IgnoreAllocation]
    private void Give(RuleContext rule, IEnumerable<int> items, HoldAttempt attempt)
    {
        List<(int Index, EntityId Item)> tried = [];
        List<HeldRecord> waiting = [];
        foreach (int index in items)
        {
            HeldRecord held = Parameters(rule).Held[index];
            if (_definitions.FindFormer(held.Definition) is null)
            {
                rule.ReportError($"There is no entity definition '{held.Definition}' any more, so {rule.Owner} has lost what was made from it.");
            }
            else if (FindPlace(rule, held, index, attempt) is { } place)
            {
                NewEntity made = _definitions.Make(held, secondsSince: Parameters(rule).SecondsSince);
                // Such as an item that respawns and was made again in its level meanwhile.
                DefinitionId? name = made.Name is { } former && rule.World.TryFind(former, out _) ? null : made.Name;
                tried.Add((index, rule.Create(made with { Name = name, Item = place with { Count = held.Count, KeepsRest = true } }, Lasts.ByItself)));
            }
            else if (attempt < HoldAttempt.OnGround)
            {
                tried.Add((index, default));
            }
            else
            {
                waiting.Add(held);
            }
        }
        if (waiting.Count > 0)
        {
            // A bag is told nothing when whoever has it is put somewhere.
            EntityId who = rule.Owner;
            while (rule.World.TryGetHolder(who, out EntityId holder))
            {
                who = holder;
            }
            rule.Attach(who, new HoldAgain(waiting, Parameters(rule).SecondsSince) { When = HoldAgainWhen.OnceSomewhere }, Lasts.ByItself);
        }
        rule.Request(_given, new HeldAgain(rule.Owner, rule.Id, tried, attempt));
    }

    private static NewItem? FindPlace(RuleContext rule, HeldRecord held, int index, HoldAttempt attempt) => attempt switch
    {
        HoldAttempt.AsBefore when held.Slots.Count > 0 => rule.World.TryFindSlots(rule.Owner, held.Slots, out SlotSet slots) ? new NewItem(rule.Owner, slots) : null,
        // Without a cell it waited for one, unless its holder has no cells at all.
        HoldAttempt.AsBefore => new NewItem(rule.Owner) { Cell = held.Cell, MayWait = held.Cell is null },
        HoldAttempt.Carried => new NewItem(rule.Owner),
        HoldAttempt.OnGround when LootScatter.TryFindBeside(rule.World, rule.Owner, index, out NavigationPlace beside) => new NewItem(beside),
        _ => null,
    };
}
