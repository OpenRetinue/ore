// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Amounts;

internal sealed class FillRule(GameAmounts amounts, Func<Life?> life) : Rule<Fill>, IReactTo<Attached>
{
    public const string Life = "life";

    private readonly GameAmounts _amounts = amounts;

    internal FillAmountOperation Operation { get; } = new();
    private readonly Func<Life?> _life = life;

    protected internal override string? FindFault(Fill parameters) => Find(parameters.Amount) is null ? Fault(parameters) : null;

    // Text only for a fault in what the game asks for.
    [IgnoreAllocation]
    private static string Fault(Fill parameters) => $"there is no amount '{parameters.Amount}'";

    protected internal override Refusal? Check(Fill parameters, EntityId owner, WorldView world) =>
        Find(parameters.Amount) is not { } amount ? Refusal.Mistake("it has no '{Subject}'", subject: parameters.Amount)
            : world.Has(owner, amount) ? null
            : Refusal.With("it has no '{Subject}'", new("ore:no-amount"), subject: parameters.Amount);

    public void React(RuleContext rule, in Attached happened)
    {
        Amount amount = Find(Parameters(rule).Amount)!;
        double full = rule.World.GetMaximum(rule.Owner, amount);
        if (amount is Life life)
        {
            if (life.CheckThatItLives(rule.World, rule.Owner) is null)
            {
                rule.Request(life.SetLife, new SetLife(rule.Owner, full) { Wakes = Parameters(rule).Wakes }).MayBeRefused();
            }
        }
        else
        {
            rule.Request(Operation, new FillAmount(rule.Owner, amount, rule.Source)).MayBeRefused();
        }
        rule.End();
    }

    internal Amount? Find(string name) =>
        string.Equals(name, Life, StringComparison.OrdinalIgnoreCase) ? _life() : _amounts.ByName.GetValueOrDefault(name);
}
