// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Setup;

namespace Ore.Presentation.Bodies;

/// <summary>The setup call of bodies for a game.</summary>
public static class BodyRules
{
    /// <summary>Reads the bodies of a game from a folder of its content.</summary>
    public static DefinitionCatalog<BodyDefinition> AddBodies(this GameSetup setup, string folder = "bodies")
    {
        ArgumentNullException.ThrowIfNull(setup);
        return setup.Content.AddDefinitions<BodyDefinition>(folder, optional: true, check: BodyDefinition.Check);
    }
}
