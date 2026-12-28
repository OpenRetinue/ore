// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;

namespace Ore.AI.Decisions;

/// <summary>Lets an actor lie there, such as asleep or in the ground, until something wakes them, and then rise. How far they are is a fact of theirs, which the
/// <see cref="RuleParameters.While"/> of their brain and of their other rules reads. The rule ends once they are up, or at once if the fact says that they were up
/// before, such as when their region is loaded again. Content calls it <c>ai:dormant</c>.</summary>
/// <param name="Fact">The fact, a choice of the owner such as <c>owner.sleep</c>. They lie there while it has its default.</param>
/// <param name="Sets">The values that the fact gets, each with the seconds since they began to rise. They come in the order that the fact has them in.</param>
public sealed record Dormant(FactName Fact, IReadOnlyDictionary<string, float> Sets) : RuleParameters
{
    /// <summary>What wakes them. Without anything they rise at once.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<DormantCause>))]
    public IReadOnlyList<DormantCause> WakesOn { get; init; } = [];

    /// <summary>The seconds between an enemy whom they notice and the moment they begin to rise. Harm and a signal do not wait.</summary>
    public float WaitSeconds { get; init; }

    /// <summary>Up to how many seconds more that may take, drawn each time, so that not all rise at once.</summary>
    public float WaitSpreadSeconds { get; init; }

    /// <summary>The clip that they play as they rise, or null for none.</summary>
    public RisingClip? Rises { get; init; }
}

/// <summary>What wakes somebody who is <see cref="Dormant"/>.</summary>
public enum DormantCause
{
    /// <summary>A blow or harm, also if a rule of theirs refuses it.</summary>
    Harm,

    /// <summary>An enemy whom they see.</summary>
    Sight,

    /// <summary>An enemy of whom a friend tells them.</summary>
    Alarm,

    /// <summary>A <see cref="Ore.Simulation.Triggers.Signal"/> that is given to them.</summary>
    Signal,
}

/// <summary>A clip that somebody plays as they rise, by an order <see cref="Ore.Simulation.Orders.Animate"/>.</summary>
/// <param name="Clip">What it is called where bodies are shown.</param>
/// <param name="Seconds">How long it takes, above 0.</param>
public sealed record RisingClip(string Clip, float Seconds);
