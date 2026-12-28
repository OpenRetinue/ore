// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Simulation.State;

namespace Ore.Simulation.Commands;

/// <summary>Somebody, or a bone of them, for a <see cref="PlaceOnBody"/>. The simulation knows the bone only by its name. As one of two ends it can also be a point.</summary>
/// <param name="Of">Who it is.</param>
/// <param name="Bone">The bone, or null for the middle of the body.</param>
[method: JsonConstructor]
public readonly record struct BodyAnchor(EntityId Of, string? Bone)
{
    /// <summary>A point of the level in place of <see cref="Of"/>, or null. Only one of two ends has it, since a place that is a point alone is a <see cref="PlaceOnBody.Point"/>.</summary>
    public Vector3? Point { get; init; }

    /// <summary>How far from the middle of the body it is, by the way they face, or null for the body itself. Then there is no <see cref="Bone"/>.</summary>
    public BodyOffset? Offset { get; init; }
}

/// <summary>Where something is that goes along with somebody: at their body or one of its bones, or between two of these or one and a point. Or it is a point of the level.</summary>
public readonly record struct PlaceOnBody
{
    /// <summary>The point, or null if it goes along with somebody.</summary>
    public Vector3? Point { get; init; }

    /// <summary>With whom it goes along, unless it is a <see cref="Point"/>.</summary>
    public BodyAnchor First { get; init; }

    /// <summary>The other end if it is between two, or null.</summary>
    public BodyAnchor? Second { get; init; }

    /// <summary>How much of the way from the first to the second it is.</summary>
    public float Share { get; init; }

    /// <summary>Whether it is that one alone: no point, and not between two.</summary>
    public bool IsOnOne => Point is null && Second is null;

    /// <summary>Finds it from where each end is, and returns false if one of them is nowhere.</summary>
    /// <param name="find">Gives where one end is, or null.</param>
    /// <param name="position">Where it is.</param>
    public bool TryFind(Func<BodyAnchor, Vector3?> find, out Vector3 position)
    {
        ArgumentNullException.ThrowIfNull(find);
        Vector3? found = Point ?? find(First);
        if (Second is { } second)
        {
            found = found is { } from && find(second) is { } to ? Vector3.Lerp(from, to, Share) : null;
        }
        position = found ?? default;
        return found is not null;
    }
}
