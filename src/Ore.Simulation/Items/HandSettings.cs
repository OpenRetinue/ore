// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Characters.Equipment;
using Ore.Content;

namespace Ore.Simulation.Items;

/// <summary>What the hands of a game are, which weapons strike, and the stances that the hands give. Content gives it in the file that
/// <see cref="HandRules.AddHands"/> names.</summary>
public sealed record HandSettings
{
    /// <summary>In <see cref="HandStance"/>, a hand whatever it holds, or nothing.</summary>
    public static readonly DefinitionId Any = new("any");

    /// <summary>In <see cref="HandStance"/>, a hand that holds nothing.</summary>
    public static readonly DefinitionId Empty = new("empty");

    /// <summary>The kind of slot that is a hand, as the layouts name it. The first one of the set in use is the main hand, and weapons strike in the order of the
    /// layout.</summary>
    public required DefinitionId Hands { get; init; }

    /// <summary>The ways to hold an item. The grip of an item is the first of its marks that is among them.</summary>
    public IReadOnlyList<DefinitionId> Grips { get; init; } = [];

    /// <summary>The grips of the weapons that strike, which a shield may not be.</summary>
    public IReadOnlyList<DefinitionId> Strikes { get; init; } = [];

    /// <summary>The stances. The first that matches wins, so special cases come first.</summary>
    public IReadOnlyList<HandStance> Stances { get; init; } = [];

    /// <summary>The stance when none matches.</summary>
    public required DefinitionId Fallback { get; init; }

    internal IEnumerable<(string Member, string Fault)> FindFaults()
    {
        if (Grips.Contains(Any) || Grips.Contains(Empty))
        {
            yield return ("$.grips", $"'{Any}' and '{Empty}' are not grips.");
        }
        foreach (DefinitionId grip in Strikes.Where(grip => !Grips.Contains(grip)))
        {
            yield return ("$.strikes", $"There is no grip '{grip}'.");
        }
        for (int index = 0; index < Stances.Count; index++)
        {
            foreach (DefinitionId grip in new[] { Stances[index].Main, Stances[index].Off }.Where(grip => grip != Any && grip != Empty && !Grips.Contains(grip)))
            {
                yield return ($"$.stances[{index}]", $"There is no grip '{grip}'.");
            }
        }
    }

    // The number of a stance is its place in the list.
    internal StanceTable CreateTable() =>
        new([.. Stances.Select((stance, index) => new StanceRule(NumberOf(stance.Main), NumberOf(stance.Off), index))], fallback: -1);

    private int NumberOf(DefinitionId grip)
    {
        if (grip == Any)
        {
            return StanceRule.Any;
        }
        for (int index = 0; index < Grips.Count; index++)
        {
            if (Grips[index] == grip)
            {
                return index;
            }
        }
        return StanceRule.Empty;
    }
}

/// <summary>One of the stances of <see cref="HandSettings"/>, as formulas name it in <c>has_stance(dual)</c>.</summary>
public sealed record Stance(DefinitionId Id) : IDefinition;

/// <summary>A stance and what the hands hold for it. An item in the main hand and others leaves those empty.</summary>
public sealed record HandStance
{
    /// <summary>The grip in the main hand, <see cref="HandSettings.Any"/> or <see cref="HandSettings.Empty"/>.</summary>
    public DefinitionId Main { get; init; } = HandSettings.Any;

    /// <summary>The grip in the off hand, and in every other one of somebody with more, <see cref="HandSettings.Any"/> or
    /// <see cref="HandSettings.Empty"/>.</summary>
    public DefinitionId Off { get; init; } = HandSettings.Any;

    /// <summary>The name of the stance, such as for the animations.</summary>
    public required DefinitionId Stance { get; init; }
}
