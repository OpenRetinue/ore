// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Collections;
using System.Numerics;
using Ore.Navigation;

namespace Ore.Simulation.Movement;

/// <summary>The goals of a walk. Whoever attacks has about ten to choose from, nearly always in one region, so it is kept once and each goal takes 12 bytes
/// in place of 32.</summary>
internal class WalkGoals : IReadOnlyList<NavigationPlace>
{
    private readonly Vector3 _first;
    private readonly NavigationRegion? _region;

    // Those behind the first, which most walks do not have.
    private readonly Vector3[]? _others;

    // Of the others, only if they differ from that of the first.
    private readonly NavigationRegion?[]? _regions;

    public WalkGoals(ReadOnlySpan<NavigationPlace> goals)
    {
        Count = goals.Length;
        if (goals.IsEmpty)
        {
            return;
        }
        (_first, _region) = goals[0];
        ReadOnlySpan<NavigationPlace> others = goals[1..];
        _others = others.IsEmpty ? null : new Vector3[others.Length];
        for (int index = 0; index < others.Length; index++)
        {
            _others![index] = others[index].Position;
            if (others[index].Region != _region)
            {
                _regions ??= new NavigationRegion?[others.Length];
            }
        }
        for (int index = 0; index < _regions?.Length; index++)
        {
            _regions[index] = others[index].Region;
        }
    }

    protected WalkGoals(WalkGoals same) => (Count, _first, _region, _others, _regions) = (same.Count, same._first, same._region, same._others, same._regions);

    public int Count { get; }

    public NavigationPlace this[int index] => index == 0 && Count > 0 ? new(_first, _region) : new(_others![index - 1], _regions is null ? _region : _regions[index - 1]);

    public bool HasSame(WalkGoals other)
    {
        if (Count != other.Count)
        {
            return false;
        }
        for (int index = 0; index < Count; index++)
        {
            if (this[index] != other[index])
            {
                return false;
            }
        }
        return true;
    }

    public IEnumerator<NavigationPlace> GetEnumerator()
    {
        for (int index = 0; index < Count; index++)
        {
            yield return this[index];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>The goals of a walk that is to be there in time or that faces something. Few are, and each fight makes thousands of the others, so those carry nothing of it.</summary>
/// <param name="goals">The goals.</param>
/// <param name="arrivesAt">See <see cref="Walk.ArrivesAt"/>.</param>
/// <param name="mostSpeed">See <see cref="Walk.MostSpeed"/>.</param>
/// <param name="faces">See <see cref="Walk.Faces"/>.</param>
internal sealed class SpecialWalkGoals(WalkGoals goals, long? arrivesAt, float? mostSpeed, Face? faces) : WalkGoals(goals)
{
    public long? ArrivesAt { get; } = arrivesAt;

    public float? MostSpeed { get; } = mostSpeed;

    public Face? Faces { get; } = faces;
}
