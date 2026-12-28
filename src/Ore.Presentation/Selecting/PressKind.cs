// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Presentation.Selecting;

/// <summary>What a press of a button turned out to be.</summary>
public enum PressKind
{
    /// <summary>Short, and in one place.</summary>
    Click,

    /// <summary>The button stayed down in one place. What it does can repeat, also while the pointer moves on.</summary>
    Hold,

    /// <summary>The pointer moved away while the button was down, such as to draw a box.</summary>
    Drag,
}
