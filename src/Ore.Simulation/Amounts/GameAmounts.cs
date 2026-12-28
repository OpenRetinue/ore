// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;


using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Amounts;

/// <summary>The amounts of the content, from <see cref="AmountRules.AddAmounts"/>. They are there once the game is built.</summary>
public sealed class GameAmounts
{
    internal const string Prefix = "amounts:";

    private readonly FactNames _names;
    private readonly Dictionary<string, Amount> _byName = new(StringComparer.OrdinalIgnoreCase);

    internal GameAmounts(FactNames names, DefinitionCatalog<AmountDefinition> definitions) => (_names, Definitions) = (names, definitions);

    internal DefinitionCatalog<AmountDefinition> Definitions { get; }

    /// <summary>The amounts by their ids.</summary>
    public IReadOnlyDictionary<string, Amount> ByName => _byName;

    /// <summary>Has somebody pay, all or nothing, as in <c>world.TryRequest(amounts.Pay, new PayAmounts(party, amounts[new("pauses")], 1), out _, out Refusal? why)</c>.</summary>
    public Operation<PayAmounts, PayAmounts> Pay { get; } = new PayAmountsOperation();

    /// <exception cref="KeyNotFoundException">There is none.</exception>
    public Amount this[DefinitionId id] => _byName[id.Value];

    internal void Add(RuleSchemaBuilder rules, DefinitionId id)
    {
        Lazy<AmountDefinition> definition = new(() => Definitions[id]);
        Amount amount = rules.AddAmount($"{Prefix}{id}", new Maximum(_names, definition), who => new AmountMaximum(who, id));
        new RegainFormulas(_names, () => (definition.Value.Regains, definition.Value.Pause, definition.Value.Beat)).AddTo(rules, amount);
        _byName.Add(id.Value, amount);
    }

    internal StateValue Begin(DefinitionId id) => Definitions[id].Starts is { } starts ? this[id].WithValue(starts) : this[id].WithFull();

    internal static IEnumerable<ContentProblem> FindLost(LoadedState loaded) =>
        loaded.Gone.Where(static name => name.StartsWith(Prefix, StringComparison.Ordinal)).Select(static name => new ContentProblem
        {
            Path = "save",
            Code = ContentErrors.UnknownDefinition,
            Message = $"The amount '{name[Prefix.Length..]}' is gone.",
        });

    private sealed class Maximum(FactNames names, Lazy<AmountDefinition> definition) : Value<AmountMaximum>
    {
        private readonly FactNames _names = names;
        private readonly Lazy<AmountDefinition> _definition = definition;

        protected internal override void Describe(in AmountMaximum question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in AmountMaximum question, WorldView world) =>
            RegainFormulas.Evaluate(_names, world, question.Of, _definition.Value.Most);
    }
}
