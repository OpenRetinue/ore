// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

using Ore.Simulation.Actors;

namespace Ore.Simulation.Combat;

/// <summary>A kind of harm, such as slashing, or a family of them, such as physical.</summary>
/// <remarks>Each share is a formula that reads whom it is about by the name alone, such as an attribute <c>slashing_resistance</c>. The shares add up with
/// those of the family, and with those that rules contribute.</remarks>
public record HarmKind : IDefinition
{
    /// <inheritdoc/>
    public required DefinitionId Id { get; init; }

    /// <summary>The family that it belongs to, which can belong to another one.</summary>
    public DefinitionReference<HarmKind>? Of { get; init; }

    /// <summary>The share that the target resists, where 1 is all of it. With less than 0 the harm grows.</summary>
    public Formula? Resisted { get; init; }

    /// <summary>The share that the source deals more in a blow or a shot, such as 0.2 for a fifth. It counts for the numbers of the blow, before
    /// what rules contribute at <see cref="AtRelease"/>.</summary>
    public Formula? Dealt { get; init; }

    /// <summary>The most that can be resisted, whatever rules contribute. Without it, that of the family counts.</summary>
    public Formula? Most { get; init; }

    /// <summary>The least that is resisted, whatever rules contribute, such as 0 so that nothing makes the harm grow. Without it, that of the
    /// family counts.</summary>
    public Formula? Least { get; init; }

    internal IEnumerable<(string Member, Formula Formula)> Formulas
    {
        get
        {
            foreach ((string member, Formula? formula) in new[] { ("resisted", Resisted), ("dealt", Dealt), ("most", Most), ("least", Least) })
            {
                if (formula is not null)
                {
                    yield return (member, formula);
                }
            }
        }
    }
}
