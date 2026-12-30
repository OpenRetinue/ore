// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Remembering;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.AI;

/// <summary>An observer knows of somebody new, or has somebody in sight who was not. It is told to them.</summary>
/// <param name="Observer">Who noticed them.</param>
/// <param name="Other">Who was noticed, or the default if it is only known where.</param>
/// <param name="How">How.</param>
/// <param name="Place">Where they are, or are said to be.</param>
/// <param name="IsSeen">Whether they are in sight.</param>
public readonly record struct Noticed(EntityId Observer, EntityId Other, DefinitionId How, NavigationPlace Place, bool IsSeen)
{
    /// <summary>Where the friend stood from whom or of whom the observer heard it, or null if it is no such news.</summary>
    internal Vector3? HeardFrom { get; init; }
}

/// <summary>A blow or a shot has met an observer who does not see whoever it came from. It is told to them, also if it harmed nobody, but not for harm by a rule such as a poison.</summary>
/// <param name="Observer">Who was struck, or nearly.</param>
/// <param name="Other">Who did it.</param>
/// <param name="Place">Where they stood.</param>
public readonly record struct StruckUnseen(EntityId Observer, EntityId Other, NavigationPlace Place);

/// <summary>Somebody is no longer in sight, but still known. It is told to the observer.</summary>
/// <param name="Observer">Who saw them.</param>
/// <param name="Other">Who is out of sight.</param>
/// <param name="Place">Where they were seen last.</param>
public readonly record struct LostSightOf(EntityId Observer, EntityId Other, NavigationPlace Place);

/// <summary>An observer no longer knows of somebody, after some time or because they died. It is told to the observer.
/// Whoever is removed from the world is no longer known either, but nothing tells it.</summary>
/// <param name="Observer">Who forgot them.</param>
/// <param name="Other">Who is forgotten, or the default if it was only known where.</param>
/// <param name="Place">Where they were last seen or said to be.</param>
public readonly record struct Forgotten(EntityId Observer, EntityId Other, NavigationPlace Place);

/// <summary>Somebody in sight has come within <see cref="Sight.Near"/> or has left it. The look notices it. Whoever goes out of sight is no
/// longer near, which only <see cref="LostSightOf"/> tells.</summary>
public readonly record struct NearnessChanged(EntityId Observer, EntityId Other, NavigationPlace Place, bool IsNear);

/// <summary>Somebody has become more of a threat to an observer.</summary>
/// <param name="Observer">Who remembers it.</param>
/// <param name="Other">Who did something.</param>
/// <param name="Threat">Their whole threat now.</param>
/// <param name="Kind">What they did, as <see cref="Provocation.Kind"/>, or <see cref="NoticedBy.ThreatChange"/>.</param>
public readonly record struct ThreatRose(EntityId Observer, EntityId Other, double Threat, DefinitionId Kind)
{
    /// <summary>As <see cref="Noticed.HeardFrom"/>.</summary>
    internal Vector3? HeardFrom { get; init; }

    /// <summary>Whether a stage of a mood of the observer did it as it began, see <see cref="MemoryChange.IsByMood"/>.</summary>
    internal bool IsByMood { get; init; }
}

/// <summary>Somebody was made less of a threat to an observer on purpose, see <see cref="Awareness.ChangeThreat"/>. That threats fade is not told.</summary>
/// <param name="Observer">Who remembers it.</param>
/// <param name="Other">Who is less of a threat.</param>
/// <param name="Threat">Their whole threat now.</param>
public readonly record struct ThreatFell(EntityId Observer, EntityId Other, double Threat)
{
    /// <summary>As <see cref="ThreatRose.IsByMood"/>.</summary>
    internal bool IsByMood { get; init; }
}
