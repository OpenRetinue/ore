// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>The part that the owner of a rule has in what the rule is asked about. It can have several at once, so this
/// cannot be compared with a single one.</summary>
public readonly record struct Role
{
    internal Role(bool isTarget, bool isSource, bool isMeans, bool isPlace, bool isMember, bool isWorn = false)
    {
        IsTarget = isTarget;
        IsSource = isSource;
        IsMeans = isMeans;
        IsPlace = isPlace;
        IsMember = isMember;
        IsWorn = isWorn;
    }

    /// <summary>The owner is an item that takes no part itself, and the rest is the part of whoever wears it. If both take part, such as
    /// the weapon of a blow and whoever strikes, it has the parts of both, and this is false.</summary>
    public bool IsWorn { get; }

    internal Role With(in Role other) => new(
        IsTarget || other.IsTarget, IsSource || other.IsSource, IsMeans || other.IsMeans, IsPlace || other.IsPlace,
        IsMember || other.IsMember, IsWorn);

    internal Role AsWorn() => new(IsTarget, IsSource, IsMeans, IsPlace, IsMember, isWorn: true);

    /// <summary>It happens to the owner, or the question is about it.</summary>
    public bool IsTarget { get; }

    /// <summary>The owner does it, such as whoever strikes.</summary>
    public bool IsSource { get; }

    /// <summary>It is done with the owner, such as the weapon of a blow.</summary>
    public bool IsMeans { get; }

    /// <summary>It happens there: the owner is a volume that a target is in, or the world.</summary>
    public bool IsPlace { get; }

    /// <summary>The owner is the group of a target.</summary>
    public bool IsMember { get; }
}
