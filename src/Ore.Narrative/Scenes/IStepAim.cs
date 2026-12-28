// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Narrative.Scenes;

/// <summary>What a step says that has a part of people turn to something, whatever else they do.</summary>
internal interface IStepAim
{
    /// <summary>Whose.</summary>
    IReadOnlyList<string> Who { get; }

    /// <summary>To whom or what, or null to let go.</summary>
    string? At { get; }

    /// <summary>For how long, or null until the next such step of the same person.</summary>
    float? Seconds { get; }
}
