// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Text.Json.Serialization;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities.Bars;

/// <summary>Gives its owner an action bar. Content calls it <c>abilities:bar</c>.</summary>
/// <param name="Rows">How many places each row has. Each row has a ready place of its own.</param>
public sealed record ActionBar(IReadOnlyList<int> Rows) : RuleParameters;

/// <summary>A place that is not empty.</summary>
internal readonly record struct BarPlace(int Row, int Place, BarAction Action, bool IsReady);

[JsonSerializable(typeof(BarPlace))]
internal sealed partial class BarForms : JsonSerializerContext;

internal sealed class ActionBarRule(ActionBars bars) : Rule<ActionBar>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<ItemsChanged>, IReactToWatched<ItemsChanged>,
    IReactTo<PlacedOnBar>
{
    internal const string Name = "abilities:bar";

    internal static readonly StackId Stack = new(Name);

    private readonly ActionBars _bars = bars;

    protected internal override Lifetime? GetLifetime(ActionBar parameters) => Lifetime.UntilRemoved;

    protected internal override bool IsLasting(ActionBar parameters) => true;

    protected internal override StackId? GetStack(ActionBar parameters) => Stack;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<ActionBar> arriving) => StackAnswer.Replace;

    protected internal override string? FindFault(ActionBar parameters)
    {
        if (parameters.Rows.Count == 0)
        {
            return "a bar has at least one row";
        }
        for (int row = 0; row < parameters.Rows.Count; row++)
        {
            if (parameters.Rows[row] < 1)
            {
                return "a row of a bar has at least one place";
            }
        }
        return null;
    }

    public void React(RuleContext rule, in Attached happened) => WatchItems(rule);

    public void React(RuleContext rule, in Awoke happened) => Settle(rule);

    public void React(RuleContext rule, in ItemsChanged happened) => Settle(rule);

    // A place that is new may name a slot of a book that nobody watches yet.
    public void React(RuleContext rule, in PlacedOnBar happened) => WatchItems(rule);

    public void ReactToWatched(RuleContext rule, EntityId watched, in ItemsChanged happened)
    {
        if (IsHeldBy(rule.World, watched, rule.Owner))
        {
            Settle(rule);
        }
        else
        {
            rule.StopWatching(watched);
        }
    }

    private void Settle(RuleContext rule)
    {
        WatchItems(rule);
        rule.Request(_bars.Settle, new SettleBar(rule.Owner)).MayBeRefused();
    }

    // Only the holder of an item is told, which is the book for a page in it.
    [IgnoreAllocation]
    private void WatchItems(RuleContext rule)
    {
        using RentedList<BarPlace> places = new();
        _bars.Find(rule.World, rule.Owner, places.List);
        if (!places.List.Exists(static place => place.Action.Kind is BarActionKind.Slot or BarActionKind.Item))
        {
            return;
        }
        using RentedList<EntityId> all = new();
        using RentedList<EntityId> inside = new();
        rule.World.FindHeld(rule.Owner, all.List);
        for (int index = 0; index < all.List.Count; index++)
        {
            EntityId item = all.List[index];
            if (rule.World.CanHold(item))
            {
                rule.Watch(item);
                rule.World.FindHeld(item, inside.List);
                all.List.AddRange(inside.List);
            }
        }
    }

    private static bool IsHeldBy(WorldView world, EntityId item, EntityId who)
    {
        while (world.IsItem(item) && world.TryGetHolder(item, out EntityId holder))
        {
            if (holder == who)
            {
                return true;
            }
            item = holder;
        }
        return false;
    }
}
