// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>Why a second dose or a second status does nothing.</summary>
internal static class DoseRefusals
{
    public static Refusal HasIt { get; } = new("they have that already") { Kind = new("ore:same-as-present") };

    public static Refusal HasStronger { get; } = new("what they have is stronger") { Kind = new("ore:stronger-present") };
}
