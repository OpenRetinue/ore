// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Facts;

/// <summary>What the value of a fact is.</summary>
public enum FactType
{
    /// <summary>Something that is so or not, such as that somebody was met.</summary>
    Flag,

    /// <summary>Any finite number, such as how many were killed.</summary>
    Number,

    /// <summary>One of several names, such as how far a quest is.</summary>
    Choice,
}
