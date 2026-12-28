// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>A number that a modifier rolls once, when the item is made, and that the item keeps.</summary>
/// <param name="Least">The least that is rolled.</param>
/// <param name="Most">The upper end, not below <paramref name="Least"/>.</param>
/// <param name="Whole">Whether only whole numbers are rolled.</param>
[JsonConverter(typeof(ModifierRollJsonConverter))]
public readonly record struct ModifierRoll(float Least, float Most, bool Whole = false)
{
    /// <summary>Whether both ends are finite and in order, and whole if only whole numbers are rolled. <see cref="Draw"/> does not check it.</summary>
    public bool IsValid => float.IsFinite(Least) && float.IsFinite(Most) && Most >= Least
        && (!Whole || (Least == MathF.Floor(Least) && Most == MathF.Floor(Most)));

    /// <summary>Draws a number, each as likely. <see cref="Most"/> itself comes only if whole numbers are rolled.</summary>
    public float Draw(RandomNumbers random)
    {
        ArgumentNullException.ThrowIfNull(random);
        return Whole ? Least + random.Next((int)(Most - Least) + 1) : Least + (float)(random.NextDouble() * (Most - Least));
    }
}
