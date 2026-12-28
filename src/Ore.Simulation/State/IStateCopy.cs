// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>A copy of what an <see cref="IStateStore"/> holds. It can be written while the simulation goes on.</summary>
internal interface IStateCopy
{
    void Clear();

    /// <summary>Writes the copy as properties of the JSON object that is open.</summary>
    void Write(Utf8JsonWriter writer);
}
