// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>The name of the number from 0 to 1 that is drawn for each of those among whom a <c>prefers</c> chooses. Its role is none of the game, so content can read it nowhere else.</summary>
internal static class DrawnNumber
{
    public const string RoleName = "draw among several";

    public const string Name = "random";
}

/// <summary>The best target of those looked at so far: the one with the highest score, of equal ones the nearest, and of two as near the one with the lower id, so that a
/// loaded world chooses the same.</summary>
internal struct BestTarget()
{
    private float _distance = float.PositiveInfinity;
    private double _score = double.NegativeInfinity;

    /// <summary>Who it is, or the default for nobody.</summary>
    public EntityId Who { get; private set; }

    /// <summary>Whether somebody would take its place. Ask this before whatever costs more, such as whether they can be seen.</summary>
    public readonly bool IsBeatenBy(EntityId who, float distance, double score = 0) =>
        score > _score || (score == _score && (distance < _distance || (distance == _distance && who.Value < Who.Value)));

    public void Set(EntityId who, float distance, double score = 0) => (Who, _distance, _score) = (who, distance, score);
}
