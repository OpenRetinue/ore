// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;

namespace Ore.Simulation.Combat;

/// <summary>A blow at the landing, as the steps of <see cref="BlowSettings"/> read it.</summary>
public readonly ref struct LandingBlow
{
    private readonly FactNames? _names;

    internal LandingBlow(WorldView world, in HarmContext context, HarmKinds? kinds, FactNames? names) =>
        (World, Context, Kinds, _names) = (world, context, kinds, names);

    /// <summary>The world as it is at the landing, before the blow changes anything.</summary>
    public WorldView World { get; }

    /// <summary>Who takes part.</summary>
    public HarmContext Context { get; }

    /// <summary>The kinds of harm of the content, or null for a game without.</summary>
    public HarmKinds? Kinds { get; }

    /// <summary>The value of a formula of a step, which reads the roles <c>source</c> and <c>target</c>. It is 0 if it names a source who is gone,
    /// of whom nothing is known but where the blow left from.</summary>
    public double Evaluate(Formula formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        if (formula.IsConstant)
        {
            return formula.Evaluate(null);
        }
        FactNames names = _names ?? throw new InvalidOperationException($"The formula '{formula}' reads names, which only steps from content can.");
        if (LacksSourceOf(formula))
        {
            return 0;
        }
        BlowOrigin origin = World.PerWorld<BlowOrigin>();
        BlowStart? before = origin.Place;
        FactScope scope = FactScope.Rent(names, World, CombatRules.Source, Context.Source, CombatRules.Target, Context.Target);
        origin.Place = Context.LeftFrom;
        try
        {
            return formula.Evaluate(scope);
        }
        finally
        {
            origin.Place = before;
            scope.Return();
        }
    }

    /// <summary>Whether a formula names a source who is gone.</summary>
    internal bool LacksSourceOf(Formula formula) => !World.Exists(Context.Source) && _names?.NamesRole(formula, CombatRules.Source) == true;
}
