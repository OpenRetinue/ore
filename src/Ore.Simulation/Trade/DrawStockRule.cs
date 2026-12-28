// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

internal sealed class DrawStockRule(Stores stores, FillStockOperation fill, ForgetStockOperation forget) : Rule<DrawStock>, IReactTo<Attached>, IReactTo<StockDrawn>
{
    public const string Name = "items:draw-stock";

    private static readonly StackId Stack = new(Name);
    private static readonly Refusal IsThere = new("its goods are there already") { Kind = new("ore:same-as-present") };
    private static readonly Refusal Closed = new("it does not trade now") { Kind = ItemRefusals.DoesNotTrade };
    private static readonly Refusal Away = new("it is away") { Kind = new("ore:away") };

    private readonly Stores _stores = stores;
    private readonly FillStockOperation _fill = fill;
    private readonly ForgetStockOperation _forget = forget;

    protected internal override Lifetime? GetLifetime(DrawStock parameters) => Lifetime.UntilRemoved;

    // It ends within the step, so nothing may put it to sleep on the way.
    protected internal override SleepReasons GetStaysAwakeWhile(DrawStock parameters) =>
        SleepReasons.OwnerDead | SleepReasons.OwnerAway | SleepReasons.OwnerHeld | SleepReasons.NotInUse | SleepReasons.NeedFails;

    protected internal override StackId? GetStack(DrawStock parameters) => Stack;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<DrawStock> arriving) =>
        present.Parameters is DrawStock other && other.Group == arriving.Parameters.Group ? StackAnswer.KeepPresent(IsThere) : StackAnswer.KeepBoth;

    protected internal override Refusal? Check(DrawStock parameters, EntityId owner, WorldView world) =>
        world.FindParameters<Store>(owner)?.Stock.ContainsKey(parameters.Group) != true ? Refusal.Mistake("it is no store with such a group")
            : world.IsAway(owner) ? Away
            : world.FindParameters<Store>(owner, alsoIdle: false) is null ? Closed
            : _stores.IsDrawn(world, owner, parameters.Group) && !CanBeDrawnAgain(parameters, Stores.FindGroup(world, owner, parameters.Group)!) ? IsThere
            : null;

    private static bool CanBeDrawnAgain(DrawStock parameters, StoreGroup group) => group.Table is not null && (parameters.Anew || group.Restocks is not null);

    // Once for each group of a store and each time that it is filled anew.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        DrawStock asked = Parameters(rule);
        EntityId visitor = rule.World.TryResolve(asked.Visitor, out EntityId who) ? who : default;
        bool isDrawn = _stores.IsDrawn(rule.World, rule.Owner, asked.Group);
        if (isDrawn && !asked.Anew)
        {
            rule.Request(_fill, new FillStock(rule.Owner, asked.Group, visitor, []) { IsVisit = true });
            return;
        }
        List<DrawnItem> drawn = _stores.Draw(rule, asked.Group, visitor);
        List<EntityId> old = _stores.FindDrawn(rule.World, rule.Owner, asked.Group);
        rule.Request(_forget, new StockForgotten(rule.Owner, asked.Group) { IsReplaced = true });
        foreach (EntityId item in old)
        {
            rule.Remove(item);
        }
        List<EntityId> made = [];
        foreach (DrawnItem item in drawn)
        {
            made.Add(rule.Create(_stores.MakeGood(item, rule.Owner, asked.Group), Lasts.ByItself));
        }
        EndlessGood[] endless = [.. drawn.Where(static item => item.IsEndless).Select(static item => new EndlessGood(item.What.Id, item.Amount, item.Made))];
        if (endless.Length > 0 || Stores.FindGroup(rule.World, rule.Owner, asked.Group)?.Restocks is not null)
        {
            rule.Attach(rule.Owner, new KeptStock(asked.Group, endless), Lasts.ByItself);
        }
        rule.Request(_fill, new FillStock(rule.Owner, asked.Group, visitor, made));
    }

    // Text only for the error that it reports.
    [IgnoreAllocation]
    public void React(RuleContext rule, in StockDrawn happened)
    {
        if (happened.Group != Parameters(rule).Group)
        {
            return;
        }
        if (happened.Lost > 0)
        {
            rule.ReportError($"The store has no room for {happened.Lost} of the goods of '{happened.Group}', so they are not there.");
        }
        rule.End();
    }
}
