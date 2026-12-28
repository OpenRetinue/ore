// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Actors;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Amounts;

/// <summary>The setup calls for amounts such as mana, and for life that comes back.</summary>
public static class AmountRules
{
    private const string AmountOf = "amount";

    /// <summary>Adds amounts from the content, such as mana. Abilities can cost and give them without being told of them. The rule <see cref="Fill"/>,
    /// <c>amounts:fill</c>, fills one, also as the command <c>fill {who} {amount}</c>.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="folder">The folder of the amounts, which may be empty.</param>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static GameAmounts AddAmounts(this GameSetup setup, string folder = "amounts")
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (setup.Amounts is not null)
        {
            throw new ArgumentException("The amounts are added already.", nameof(setup));
        }
        FactNames names = setup.Facts;
        DefinitionCatalog<AmountDefinition> catalog = setup.Content.AddDefinitions<AmountDefinition>(folder, optional: true, check: FindFaults);
        GameAmounts amounts = new(names, catalog);
        setup.Amounts = amounts;
        names.AddFunction(ActorFunction.Of<AmountDefinition>(
            AmountOf,
            FormulaType.Number,
            (world, who, amount) => world.FindWhoHas(who, amounts[amount.Id]) is var owner && owner != default ? (float)world.Get(owner, amounts[amount.Id]) : 0,
            isSteady: false));
        setup.Rules.States.LetGo(GameAmounts.Prefix, name =>
            DefinitionId.TryCreate(name[GameAmounts.Prefix.Length..], out DefinitionId id) ? $"{GameAmounts.Prefix}{catalog.CurrentIdOf(id)}" : name);
        setup.Rules.States.LetGo(RuleSchemaBuilder.FellAtPrefix + GameAmounts.Prefix);
        setup.Rules.States.LetGo(RuleSchemaBuilder.BeatsFromPrefix + GameAmounts.Prefix);
        setup.Rules.AddLoadCheck(GameAmounts.FindLost);
        FillRule fill = new(amounts, () => setup.Rules.Life);
        setup.Rules.AddRule("amounts:fill", 1, fill);
        setup.Rules.AddOperation("amounts:fill-amount", fill.Operation);
        setup.Rules.AddOperation(PayAmountsOperation.Name, amounts.Pay);
        setup.Commands.Add(
            "fill",
            [CommandParameter.Actor("who"), CommandParameter.Known("amount", "an amount", name => fill.Find(name) is not null)],
            static call => new Attach(call["who"], new Fill(call.GetText("amount"))),
            waits: false);
        setup.AddFirstStep(() =>
        {
            foreach (DefinitionId id in setup.Content.FindIds(folder))
            {
                amounts.Add(setup.Rules, id);
                if (FormulaVariables.TryGetName(new($"{id}_coming"), out string coming) && !names.IsTaken(coming))
                {
                    names.AddActorNumber(coming, (world, who) => (float)world.GetComing(who, amounts[id]));
                }
            }
        });
        return amounts;

        IEnumerable<DefinitionFault> FindFaults(AmountDefinition amount)
        {
            if (amount.Id == new DefinitionId(FillRule.Life))
            {
                yield return new("$.id", $"'{FillRule.Life}' is the name of life, which an amount cannot take.");
            }
            if (RegainFormulas.ReadsOthers(names, amount.Most))
            {
                yield return new("$.most", RegainFormulas.OnlyOwner);
            }
            if (amount.Most.Calls.Any(call => call.Argument == amount.Id && names.Functions[call.Function].Name == AmountOf))
            {
                yield return new("$.most", "The most of an amount cannot read the amount itself.");
            }
            foreach ((string member, string fault) in RegainFormulas.FindFaults(names, amount.Regains, amount.Pause, amount.Beat))
            {
                yield return new(member, fault);
            }
            if (amount.Starts is { } starts && !(starts >= 0 && double.IsFinite(starts)))
            {
                yield return new("$.starts", "It is 0 or more, and finite.");
            }
        }
    }

    /// <summary>Declares the rule <see cref="SlowTime"/>, <c>ore:slow-time</c>, which slows time for the whole world. What it can cost are the amounts of
    /// <see cref="AddAmounts"/>.</summary>
    /// <param name="setup">The game.</param>
    /// <exception cref="ArgumentException">It is declared already.</exception>
    public static void AddSlowTime(this GameSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        setup.Rules.AddEngineRule(SlowTimeRule.Name, 1, new SlowTimeRule(setup.Rules.AddTimeScale(), () => setup.Amounts));
    }

    /// <summary>Lets life come back by itself as a file of content says, in <see cref="LifeRegaining"/>. Without the file, only what rules contribute comes back.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="life">The life of the game.</param>
    /// <param name="path">The file, which a mod can replace.</param>
    /// <exception cref="ArgumentException">Life comes back already.</exception>
    public static void AddLifeRegaining(this GameSetup setup, Life life, string path = "combat/life.json")
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(life);
        ContentRecord<LifeRegaining> record = setup.Content.AddRecord<LifeRegaining>(path, optional: true);
        new RegainFormulas(setup.Facts, () => (record.ValueOrDefault?.Regains, record.ValueOrDefault?.Pause, record.ValueOrDefault?.Beat ?? 1)).AddTo(setup.Rules, life);
        setup.AddLastStep(() => RegainFormulas.FindFaults(setup.Facts, record.ValueOrDefault?.Regains, record.ValueOrDefault?.Pause, record.ValueOrDefault?.Beat ?? 1).Select(fault => new ContentProblem
        {
            Path = record.Path,
            Code = ContentErrors.Invalid,
            Message = fault.Fault,
            JsonPath = fault.Member,
        }));
    }
}
