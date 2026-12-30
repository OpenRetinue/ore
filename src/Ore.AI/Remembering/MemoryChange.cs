// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

internal enum MemoryChangeKind
{
    /// <summary>Somebody is noticed, or is told about again.</summary>
    Notice,

    /// <summary>The observer looks, and brings everybody whom they know up to date.</summary>
    Look,

    /// <summary>The observer alarms friends about all of whom that is due.</summary>
    Alarm,

    /// <summary>Those whose time is up are forgotten.</summary>
    Forget,

    /// <summary>Somebody has died, and is forgotten.</summary>
    Died,

    /// <summary>Somebody whom the observer knows has attacked them or a friend.</summary>
    Attack,

    /// <summary>Somebody, or everybody, becomes more or less of a threat on purpose.</summary>
    ChangeThreat,

    /// <summary>The time in which threats halve may have changed. What is there is first worked out with the one before.</summary>
    ThreatRate,
}

/// <summary>A change to what an observer knows, which lands on the list as it is then, so that several changes in one step add up.</summary>
/// <param name="Kind">What changes.</param>
/// <param name="Observer">Whose awareness it is.</param>
/// <param name="Table">The use that keeps their list.</param>
internal readonly record struct MemoryChange(MemoryChangeKind Kind, EntityId Observer, EntityId Table)
{
    /// <summary>Who is noticed or has died, or the default if it is only known where somebody is. Whose threat changes, or the default for everybody.</summary>
    public EntityId Other { get; init; }

    public DefinitionId How { get; init; }

    /// <summary>Where they are said to be, or null for where they are.</summary>
    public NavigationPlace? Place { get; init; }

    public double Amount { get; init; }

    /// <summary>The harm that it comes from, or null.</summary>
    public HarmContext? Harm { get; init; }

    /// <summary>The threat, if whoever tells it has asked for it already, or null.</summary>
    public double? Threat { get; init; }

    /// <summary>For a change of threat on purpose, what a threat is multiplied by, before <see cref="Added"/>.</summary>
    public double Factor { get; init; }

    /// <summary>For a change of threat on purpose, what is added to it, which can be less than 0.</summary>
    public double Added { get; init; }

    /// <summary>For a change of threat on purpose, to which share of the greatest threat of anybody else it rises at least, in place of the other two, or null.</summary>
    public double? ShareOfGreatest { get; init; }

    /// <summary>For a look, as <see cref="Looked.Range"/>.</summary>
    public float Range { get; init; }

    /// <summary>For a look, as <see cref="Looked.Near"/>.</summary>
    public float Near { get; init; }

    /// <summary>For a look, the use that keeps the memory of the observer's group, or the default for none.</summary>
    public EntityId Memory { get; init; }

    /// <summary>For a look, how near a member has to have stood for the observer to learn from the memory.</summary>
    public float MemoryRange { get; init; }

    /// <summary>When somebody was noticed whom the observer learns of only now, or null for now.</summary>
    public long? Since { get; init; }

    /// <summary>Where the friend stood from whom or of whom the observer hears it, or null if it is no such news.</summary>
    public Vector3? HeardFrom { get; init; }

    /// <summary>For a change of threat on purpose, whether a stage of a mood of the observer does it as it begins. When they decide about that is up to what raised the mood.</summary>
    public bool IsByMood { get; init; }
}

/// <summary>What a change to what an observer knows tells, in that order.</summary>
/// <param name="Told">Worked out when the change lands, and given back once it is told.</param>
internal readonly record struct MemoryOutcome(List<Told> Told);

internal enum ToldKind
{
    Noticed,
    LostSight,
    Forgotten,
    Nearness,
    ThreatRose,
    ThreatFell,
    StruckUnseen,

    /// <summary>Always last, with when the next one is forgotten if that can be sooner than before.</summary>
    Changed,
}

internal readonly record struct Told(ToldKind Kind, EntityId Other, DefinitionId How, NavigationPlace Place, bool Flag, double Threat)
{
    public long? ForgetTick { get; init; }

    public Vector3? HeardFrom { get; init; }
}

/// <summary>What an observer knows has changed. It is told to them, to their awareness and to whoever was newly noticed.</summary>
/// <param name="Observer">Whose awareness it is.</param>
/// <param name="ForgetTick">When the next one is forgotten, <see cref="long.MaxValue"/> for nobody, or null if nobody is forgotten sooner than before.</param>
internal readonly record struct KnownChanged(EntityId Observer, long? ForgetTick);
