// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <summary>What moves a body by its own will, as others see it.</summary>
internal interface IMover
{
    bool IgnoresOthers { get; }

    int Precedence { get; }
}
