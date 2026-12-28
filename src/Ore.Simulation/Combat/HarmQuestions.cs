// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>Asks for the least or the most that a part of some harm does. Rules contribute through
/// <see cref="IContribute{TQuestion}"/>. One that does not look at <see cref="IsMost"/> contributes to both. After the round, a
/// most that is below the least is raised to it.</summary>
/// <typeparam name="TRound"><see cref="AtRelease"/> or <see cref="AtLanding"/>.</typeparam>
/// <param name="Context">Who takes part.</param>
/// <param name="Kind">The kind of the part. Several parts can have the same one, unless they are always there.</param>
/// <param name="IsMost">Whether it is the most, and not the least.</param>
/// <param name="Base">The number before this round.</param>
public readonly record struct HarmBound<TRound>(HarmContext Context, DefinitionId Kind, bool IsMost, double Base)
    where TRound : struct, IBlowRound;

/// <summary>Asks for the chance that a part of some harm is there, where 1 is always.</summary>
/// <inheritdoc cref="HarmBound{TRound}" path="/typeparam"/>
/// <inheritdoc cref="HarmBound{TRound}" path="/param[@name!='IsMost']"/>
public readonly record struct PartChance<TRound>(HarmContext Context, DefinitionId Kind, double Base)
    where TRound : struct, IBlowRound;

/// <summary>Asks for the chance of a blow to hit, where 1 is always.</summary>
/// <inheritdoc cref="HarmBound{TRound}" path="/typeparam"/>
/// <inheritdoc cref="HarmBound{TRound}" path="/param[@name='Context' or @name='Base']"/>
public readonly record struct HitChance<TRound>(HarmContext Context, double Base)
    where TRound : struct, IBlowRound;

/// <summary>Asks for the chance that a blow which hits is critical, where 1 is always.</summary>
/// <inheritdoc cref="HarmBound{TRound}" path="/typeparam"/>
/// <inheritdoc cref="HarmBound{TRound}" path="/param[@name='Context' or @name='Base']"/>
public readonly record struct CriticalChance<TRound>(HarmContext Context, double Base)
    where TRound : struct, IBlowRound;

/// <summary>Asks for how much a critical blow does, as a factor of what was drawn.</summary>
/// <inheritdoc cref="HarmBound{TRound}" path="/typeparam"/>
/// <inheritdoc cref="HarmBound{TRound}" path="/param[@name='Context' or @name='Base']"/>
public readonly record struct CriticalFactor<TRound>(HarmContext Context, double Base)
    where TRound : struct, IBlowRound;

/// <summary>Asks for the chance of the target to avoid a blow by one of the game's <see cref="AvoidanceStep"/>, where 1 is always. It
/// is asked after both rounds, with those of the round <see cref="AtLanding"/>.</summary>
/// <param name="Context">Who takes part.</param>
/// <param name="Kind">The step, as in <see cref="AvoidanceStep.Kind"/>.</param>
/// <param name="Base">Its chance before rules contribute.</param>
public readonly record struct AvoidanceChance(HarmContext Context, DefinitionId Kind, double Base) : INamesParticipants
{
    void INamesParticipants.Describe(QuestionScope scope) => HarmValues.DescribeLanding(Context, scope);
}

/// <summary>Whether a reaction answers a blow of which nothing lands. A rule that does adds 1, and hears of <see cref="BlowAvoided"/>. Only if one does, it is worked out what the
/// blow would have done. The target is asked, the source and what carries the blow.</summary>
/// <param name="Context">Who takes part.</param>
/// <param name="End">How the blow ended.</param>
public readonly record struct AnswersAvoided(HarmContext Context, BlowEnd End);

/// <summary>Asks for the share of a part of some harm that is resisted, where 1 is all of it. With less than 0, the harm grows.
/// Those of the round <see cref="AtLanding"/> are asked, after both rounds. With a weapon in hand the source is one of them, so a
/// rule that protects its owner looks whether that is the target.</summary>
/// <inheritdoc cref="HarmBound{TRound}" path="/param[@name='Context' or @name='Kind']"/>
public readonly record struct Resistance(HarmContext Context, DefinitionId Kind) : INamesParticipants
{
    void INamesParticipants.Describe(QuestionScope scope) => HarmValues.DescribeLanding(Context, scope);
}

/// <summary>The armour of the target against a blow, for an <see cref="ArmourStep"/>. Those of the round <see cref="AtLanding"/> are asked.</summary>
/// <param name="Context">The blow.</param>
/// <param name="Base">The armour of the step.</param>
public readonly record struct Armour(HarmContext Context, double Base) : INamesParticipants
{
    void INamesParticipants.Describe(QuestionScope scope) => HarmValues.DescribeLanding(Context, scope);
}
