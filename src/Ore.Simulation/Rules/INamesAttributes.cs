// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Rules;

/// <summary>Beside <see cref="IContribute{TQuestion}"/> for an attribute, names the attributes to which a rule contributes. It is asked about no other, and what reads
/// none of them stays kept when the rule is attached, ends, sleeps or wakes.</summary>
/// <typeparam name="TParameters">The parameters of the rule.</typeparam>
public interface INamesAttributes<in TParameters>
    where TParameters : RuleParameters
{
    /// <summary>Whether what a use contributes stays the same for as long as it is attached and nothing changes that it notes, so that it is not asked again each time.
    /// Such a rule may read its parameters and definitions, such as that of the item to which it is attached, what it notes with <see cref="WorldView.NoteRead"/>, and
    /// nothing else. By default it is false.</summary>
    bool IsSteady => false;

    /// <summary>Adds each attribute to which a use contributes. It is called when the use is attached or loaded or gets other parameters.</summary>
    /// <param name="parameters">The parameters of the use.</param>
    /// <param name="attributes">Takes the attributes.</param>
    void NameAttributes(TParameters parameters, List<DefinitionId> attributes);
}
