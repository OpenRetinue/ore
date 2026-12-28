// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>Asks for harm to an actor by a rule, such as a poison, through <see cref="Life.Harm"/>. A blow is a
/// <see cref="Strike"/>. The numbers are finished as far as the source goes: only the round <see cref="AtLanding"/> is asked, and
/// then the <see cref="Resistance"/>. A rule that wants the bonuses of its source uses <see cref="Life.Release(WorldView, EntityId, EntityId, in BlowNumbers)"/> first.</summary>
/// <param name="Target">Who is harmed.</param>
/// <param name="Parts">How much, for each kind.</param>
public readonly record struct Harm(EntityId Target, HarmList<HarmRange> Parts)
{
    /// <summary>Asks for harm of one kind, with nothing to draw.</summary>
    public Harm(EntityId target, double amount, DefinitionId kind = default)
        : this(target, [new HarmRange(kind, amount, amount)])
    {
    }

    /// <summary>Who does it, if anyone.</summary>
    public EntityId Source { get; init; }

    /// <summary>What it is done with, such as a fire on the ground.</summary>
    public EntityId Means { get; init; }

    /// <inheritdoc cref="Strike.Ability"/>
    public DefinitionId Ability { get; init; }

    /// <inheritdoc cref="Strike.IsReaction"/>
    public bool IsReaction { get; init; }

    /// <summary>Whether it was passed on, as in <see cref="HarmContext.IsPassedOn"/>. Its numbers are finished, so only the <see cref="Resistance"/> is asked.</summary>
    public bool IsPassedOn { get; init; }

    internal HarmContext Context => new() { Target = Target, Source = Source, Means = Means, Ability = Ability, IsReaction = IsReaction, IsPassedOn = IsPassedOn };
}
