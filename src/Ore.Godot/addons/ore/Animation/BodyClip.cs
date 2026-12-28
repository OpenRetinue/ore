// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

namespace Ore.Godot;

/// <summary>A clip that a body plays instead of moving, for one purpose. The same clip for another purpose is another of these.</summary>
/// <param name="name">Its name in the library of the model.</param>
/// <param name="length">In seconds.</param>
/// <param name="hitAt">Where in the clip the effect of an action falls, in seconds.</param>
/// <param name="isLoop">Whether it is repeated.</param>
internal sealed class BodyClip(string name, float length, float hitAt = 0, bool isLoop = false)
{
    public string Name => name;

    public float Length => length;

    public float HitAt => hitAt;

    public bool IsLoop => isLoop;
}
