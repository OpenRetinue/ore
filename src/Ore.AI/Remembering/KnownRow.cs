// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

internal enum AlarmState
{
    /// <summary>There is nothing to tell.</summary>
    None,

    /// <summary>They were noticed, and the alarm is to come.</summary>
    Due,

    /// <summary>The last alarm was about them.</summary>
    Given,
}

/// <summary>What an actor knows about one other, as an entry of the list that their awareness keeps.</summary>
/// <param name="Other">Who it is, or the default if it is only known where somebody is.</param>
/// <param name="How">How they were noticed last.</param>
/// <param name="Place">Where they were last seen or said to be.</param>
/// <param name="IsSeen">Whether they were in sight at the last look.</param>
/// <param name="IsJustSeen">Whether they came into sight only at that look.</param>
/// <param name="IsNear">Whether they were near at the last look, see <see cref="Sight.Near"/>.</param>
/// <param name="Alarm">Whether the actor still has to alarm friends about them.</param>
/// <param name="Threat">The threat at <paramref name="ThreatTick"/>.</param>
/// <param name="ThreatTick">When the threat was worked out.</param>
/// <param name="ForgetTick">When they are forgotten, or <see cref="long.MaxValue"/> while they are in sight or for ever.</param>
/// <param name="LastTick">When it last changed, so that the stalest goes first when the list is full.</param>
/// <param name="RoseTick">When the threat last rose, or null if it never did.</param>
internal readonly record struct KnownRow(
    WeakId Other, DefinitionId How, NavigationPlace Place, bool IsSeen, bool IsJustSeen, bool IsNear, AlarmState Alarm, double Threat, long ThreatTick, long ForgetTick, long LastTick, long? RoseTick)
{
    /// <summary>Whether they have attacked the observer or somebody whose harm the observer shares, also if it harmed nobody.</summary>
    public bool HasAttacked { get; init; }

    public double GetThreat(long tick, double halvesInTicks) =>
        Threat == 0 ? 0 : Threat * Math.Pow(0.5, (tick - ThreatTick) / halvesInTicks);
}
