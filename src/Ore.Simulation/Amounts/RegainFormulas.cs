// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Amounts;

/// <summary>How an amount comes back, as formulas of whoever has it, which are read anew each time.</summary>
internal sealed class RegainFormulas(FactNames names, Func<(Formula? Regains, Formula? Pause, float Beat)> read)
{
    private readonly FactNames _names = names;
    private readonly Func<(Formula? Regains, Formula? Pause, float Beat)> _read = read;

    public void AddTo(RuleSchemaBuilder rules, Amount amount) => rules.AddRegaining(amount, new Rate(this), GetPause, MayPause, () => _read().Beat);

    /// <summary>What is wrong with them, by the member.</summary>
    public static IEnumerable<(string Member, string Fault)> FindFaults(FactNames names, Formula? regains, Formula? pause, float beat)
    {
        foreach ((string member, Formula? formula) in new[] { ("$.regains", regains), ("$.pause", pause) })
        {
            if (formula is not null && ReadsOthers(names, formula))
            {
                yield return (member, OnlyOwner);
            }
        }
        if (pause is { IsConstant: true } && !(pause.Evaluate(null) is >= 0 and < float.PositiveInfinity))
        {
            yield return ("$.pause", "It is 0 or more, and finite.");
        }
        if (!(beat > 0 && float.IsFinite(beat)))
        {
            yield return ("$.beat", "It is above 0, and finite.");
        }
    }

    public const string OnlyOwner = "An amount is worked out from its owner alone, so its formulas have no names with a role such as 'target.strength'.";

    public static bool ReadsOthers(FactNames names, Formula formula) => names.RolesIn(formula).Any(static role => role != FactNames.Owner);

    public static float Evaluate(FactNames names, WorldView world, EntityId who, Formula formula)
    {
        FactScope scope = FactScope.Rent(names, world, FactNames.Owner, who);
        try
        {
            return formula.Evaluate(scope);
        }
        finally
        {
            scope.Return();
        }
    }

    private bool MayPause() => _read().Pause is { } pause && !(pause.IsConstant && pause.Evaluate(null) <= 0);

    private float GetPause(WorldView world, EntityId who) => _read().Pause is { } pause ? Evaluate(_names, world, who, pause) : 0;

    private sealed class Rate(RegainFormulas formulas) : Value<Regain>
    {
        private readonly RegainFormulas _formulas = formulas;

        protected internal override void Describe(in Regain question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in Regain question, WorldView world) =>
            _formulas._read().Regains is { } formula ? Evaluate(_formulas._names, world, question.Of, formula) : 0;
    }
}
