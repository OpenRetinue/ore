// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Navigation;

namespace Ore.Simulation.Movement;

/// <summary>Keeps for one step in which directions around a middle nobody can stand, since all who want to stand around one target ask the same.</summary>
internal sealed class ClosedGround
{
    private readonly Dictionary<(int AgentType, NavigationPlace Middle, float Distance, float Radius), (int First, int Count)> _known = [];
    private readonly List<(float From, float To)> _arcs = [];
    private (long Tick, long Revision, long Additions) _knownIn;

    /// <summary>Forgets what was known in another step or on other ground.</summary>
    public void Refresh(long tick, INavigator navigator)
    {
        (long, long, long) now = (tick, navigator.Revision, navigator.Additions);
        if (_knownIn != now)
        {
            _known.Clear();
            _arcs.Clear();
            _knownIn = now;
        }
    }

    public bool TryAddTo(List<(float From, float To)> closed, int agentType, in NavigationPlace middle, in PlaceAround around)
    {
        if (!_known.TryGetValue((agentType, middle, around.Distance, around.Radius), out (int First, int Count) known))
        {
            return false;
        }
        closed.AddRange(CollectionsMarshal.AsSpan(_arcs).Slice(known.First, known.Count));
        return true;
    }

    public void Keep(ReadOnlySpan<(float From, float To)> closed, int agentType, in NavigationPlace middle, in PlaceAround around)
    {
        _known.Add((agentType, middle, around.Distance, around.Radius), (_arcs.Count, closed.Length));
        _arcs.AddRange(closed);
    }
}
