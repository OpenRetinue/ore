// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;

namespace Ore.Simulation.Amounts;

/// <summary>How life comes back by itself. Content gives it in the file that <see cref="AmountRules.AddLifeRegaining"/> names. The formulas read whoever has the
/// life, by the name alone.</summary>
public sealed record LifeRegaining
{
    /// <summary>How much life comes back per second, as in <c>max_life * 0.01</c>, or null for none but what rules contribute. Below 0 counts as 0.</summary>
    public Formula? Regains { get; init; }

    /// <summary>For how many seconds nothing comes back after some life was lost, as in <c>is_down ? 10 : 0</c>, or null for none. It is asked anew at each beat.</summary>
    public Formula? Pause { get; init; }

    /// <summary>The seconds from one beat to the next, at which what has come back since the last is given. It is rounded to the nearest step, and is one step at least.</summary>
    public float Beat { get; init; } = 1;
}
