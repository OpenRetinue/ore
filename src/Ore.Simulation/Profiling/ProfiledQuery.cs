// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Physics;

namespace Ore.Simulation.Profiling;

/// <summary>A query of the bodies that records the search as a part of its own. The search is done when the listing begins, so the
/// body of the loop is not in it.</summary>
internal readonly struct ProfiledQuery(BroadPhase.Query query, ProfilerMarker marker)
{
    public BroadPhase.Enumerator GetEnumerator()
    {
        using ProfilerScope scope = marker.Begin();
        return query.GetEnumerator();
    }
}

internal static class ProfiledQueries
{
    public static ProfiledQuery Timed(this BroadPhase.Query query, ProfilerMarker marker) => new(query, marker);
}
