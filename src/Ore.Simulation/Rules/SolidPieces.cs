// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using Ore.Physics;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>The pieces of the solid ground that rules of one world have put there. A piece that no rule speaks of any more is taken away. A world that gets the same ground
/// later, such as one that is loaded, takes away what the one before put there and its own rules do not.</summary>
internal sealed class SolidPieces
{
    private static readonly ConditionalWeakTable<ISolidGround, SolidPieces> LastOn = [];

    private readonly ISolidGround? _ground;
    private HashSet<ulong> _there = [];
    private HashSet<ulong> _next = [];
    private bool _keepsTheRest;

    public SolidPieces(ISolidGround? ground)
    {
        _ground = ground;
        if (ground is not null)
        {
            if (LastOn.TryGetValue(ground, out SolidPieces? last))
            {
                _there.UnionWith(last._there);
            }
            LastOn.AddOrUpdate(ground, this);
        }
    }

    /// <summary>Begins to ask all rules.</summary>
    public void Begin()
    {
        _next.Clear();
        _keepsTheRest = false;
    }

    /// <summary>Lets nothing be taken away until the next <see cref="Begin"/>, since a rule that failed could not say which piece is its own.</summary>
    public void KeepTheRest() => _keepsTheRest = true;

    /// <summary>Puts a piece where a rule says it is, or takes it away.</summary>
    /// <returns>False if the ground has the piece and cannot take it away.</returns>
    public bool Set(in SolidPiece piece)
    {
        if (_ground is null)
        {
            return true;
        }
        if (!piece.IsAway)
        {
            _next.Add(piece.Key);
        }
        return !_ground.Move(piece.Key, piece.Position, piece.Orientation) || _ground.SetAway(piece.Key, piece.IsAway) || !piece.IsAway;
    }

    /// <summary>Takes away what was there and what no rule has put there since <see cref="Begin"/>.</summary>
    public void TakeAwayTheRest()
    {
        if (_keepsTheRest)
        {
            _there.UnionWith(_next);
            return;
        }
        foreach (ulong key in _there)
        {
            if (!_next.Contains(key))
            {
                _ground!.SetAway(key, true);
            }
        }
        (_there, _next) = (_next, _there);
    }
}
