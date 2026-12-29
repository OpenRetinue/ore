// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <summary>The parameters of a rule that makes its owner, a volume, a platform. What rules remember on its deck and whoever is in the air above it then go along from its first ride on. Without such a rule it is known as a
/// platform once <see cref="MovePlatform"/> has moved it.</summary>
public interface IPlatform
{
    /// <summary>Whether whoever stands on it goes along with it.</summary>
    bool Carries { get; }
}
