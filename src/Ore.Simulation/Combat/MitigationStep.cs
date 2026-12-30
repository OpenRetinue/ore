// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Combat;

/// <summary>A step that lowers what a blow does after resistance, such as armour. A game adds its own kinds as variants of content, with
/// <c>Content.AddVariant&lt;MitigationStep, T&gt;</c>, and lists them in <see cref="BlowSettings.Mitigation"/>.</summary>
/// <remarks>Steps that need to know the game are its own variants, for example a share by difficulty for each side, a share by the gap
/// between the levels of source and target, or classes of attack that alone may harm an object such as a door.</remarks>
public abstract record MitigationStep
{
    /// <summary>What is wrong with its settings, or null.</summary>
    public virtual string? FindFault() => null;

    /// <summary>Its formulas with the members that hold them, such as <c>.base</c>, so that content is told of names that a blow does not
    /// have.</summary>
    public virtual IEnumerable<(string Member, Formula Formula)> Formulas => [];

    /// <summary>Lowers the parts of a blow that hits, in <see cref="HarmPart.AfterResistance"/>. It is asked in each blow, so it should not
    /// allocate.</summary>
    /// <param name="blow">The blow, which also evaluates formulas.</param>
    /// <param name="parts">The parts after resistance and the steps before it.</param>
    protected internal abstract HarmList<HarmPart> Mitigate(in LandingBlow blow, in HarmList<HarmPart> parts);

    /// <summary>The parts, with those of the kinds in <paramref name="counts"/>, or of their families, scaled. Without any, all are.</summary>
    protected static HarmList<HarmPart> Scale(in HarmList<HarmPart> parts, double factor, IReadOnlyList<DefinitionId> counts, HarmKinds? kinds)
    {
        HarmList<HarmPart> scaled = default;
        foreach (HarmPart part in parts)
        {
            scaled.Add(Counts(counts, part.Kind, kinds) ? part with { AfterResistance = part.AfterResistance * factor } : part);
        }
        return scaled;
    }

    /// <summary>What the parts of the kinds in <paramref name="counts"/>, or of their families, add up to after resistance. Without any, all count.</summary>
    protected static double Total(in HarmList<HarmPart> parts, IReadOnlyList<DefinitionId> counts, HarmKinds? kinds)
    {
        double total = 0;
        foreach (HarmPart part in parts)
        {
            total += Counts(counts, part.Kind, kinds) ? part.AfterResistance : 0;
        }
        return total;
    }

    /// <summary>As <see cref="Total"/>, but before resistance and all steps.</summary>
    private protected static double TotalBeforeResistance(in HarmList<HarmPart> parts, IReadOnlyList<DefinitionId> counts, HarmKinds? kinds)
    {
        double total = 0;
        foreach (HarmPart part in parts)
        {
            total += Counts(counts, part.Kind, kinds) ? part.BeforeResistance : 0;
        }
        return total;
    }

    private static bool Counts(IReadOnlyList<DefinitionId> counts, DefinitionId kind, HarmKinds? kinds)
    {
        for (int index = 0; index < counts.Count; index++)
        {
            if (HarmKinds.IsWithin(kinds, kind, counts[index]))
            {
                return true;
            }
        }
        return counts.Count == 0;
    }
}
