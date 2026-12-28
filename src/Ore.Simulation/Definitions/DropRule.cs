// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>Lays what its owner drops around the body, once. The engine attaches it to somebody who dies. It stays as the mark that this has
/// happened, so that who comes back to life and dies again drops nothing more.</summary>
/// <param name="Of">The definition of the owner.</param>
/// <param name="Killer">Who killed it, or nobody.</param>
internal sealed record Dropped(DefinitionId Of, WeakId Killer) : RuleParameters;

internal sealed class DropRule(EntityDefinitions definitions, DrawnItems drawn, TellLootOperation tell) : Rule<Dropped>, IReactTo<Attached>
{
    internal const string Name = "ore:dropped";

    private static readonly StackId Stack = new(Name);
    private static readonly Refusal HasDropped = new("it has dropped that already") { Kind = new("ore:same-as-present") };

    private readonly EntityDefinitions _definitions = definitions;
    private readonly DrawnItems _drawn = drawn;
    private readonly TellLootOperation _tell = tell;

    protected internal override Lifetime? GetLifetime(Dropped parameters) => Lifetime.UntilRemoved;

    protected internal override SleepReasons GetStaysAwakeWhile(Dropped parameters) => SleepReasons.OwnerDead | SleepReasons.OwnerAway;

    protected internal override StackId? GetStack(Dropped parameters) => Stack;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Dropped> arriving) => StackAnswer.KeepPresent(HasDropped);

    // Once for each death.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        EntityId killer = rule.World.TryResolve(Parameters(rule).Killer, out EntityId who) ? who : default;
        FactScope scope = _drawn.ScopeOf(rule.World, rule.Owner, killer);
        List<DrawnItem> items = [];
        foreach (Drop drop in _definitions.Find(Parameters(rule).Of)?.Drops ?? [])
        {
            if (drop.Item is { } item)
            {
                DrawnItems.Add(items, item.Definition, drop.Amount, default);
            }
            else
            {
                _drawn.Draw(drop.Table!.Definition, scope, rule, items);
            }
        }
        if (items.Count > 0 && !DrawnItems.CanLieAt(rule.World, rule.Owner))
        {
            rule.ReportError($"'{Parameters(rule).Of}' stands nowhere, so what it drops is lost.");
            return;
        }
        _drawn.Lay(rule, items, killer, _tell);
    }
}
