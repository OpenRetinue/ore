// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Presentation.Bodies;

/// <summary>The bones with which a body that goes elsewhere than it faces turns its legs to the way, as far as no clip goes there. The names are those of the model.</summary>
public sealed record StrafeDefinition
{
    /// <summary>The hips, from which the legs and the spine hang.</summary>
    public required string Hips { get; init; }

    /// <summary>The bones of the spine from the lowest up, of which each turns an equal part back, so that all above them faces as before.</summary>
    public required IReadOnlyList<string> Spine { get; init; }

    /// <summary>Finds what is wrong with it.</summary>
    internal IEnumerable<DefinitionFault> FindFaults()
    {
        if (Spine.Count == 0)
        {
            yield return new DefinitionFault("$.strafe.spine", "At least one bone of the spine turns back what the hips turn.");
        }
    }
}
