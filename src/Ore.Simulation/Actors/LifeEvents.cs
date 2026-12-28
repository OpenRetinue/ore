// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Actors;

/// <summary>Harm by a rule landed on the target, even if nothing of it was left. It comes before the events about its life, and
/// is not told of a blow.</summary>
public readonly record struct Harmed(HarmOutcome Outcome);

/// <summary>A rule has refused harm by a rule or a command, such as that of a fire to somebody whom nothing can harm. It is told each time, and not if the target is dead or
/// gone. A blow has <see cref="Abilities.StrikeRefused"/>.</summary>
/// <param name="Context">Who takes part.</param>
/// <param name="Why">The refusal of the rule. Its kind is there always, but its words can be missing where nobody waits for the answer.</param>
public readonly record struct HarmRefused(HarmContext Context, Refusal Why);

/// <summary>Somebody struck at the target, whether or not the blow hit. The outcome says how it ended.</summary>
public readonly record struct Attacked(HarmOutcome Outcome);

/// <summary>A blow hit the target. It comes after <see cref="Attacked"/> and before the events about life.</summary>
public readonly record struct Struck(HarmOutcome Outcome);

/// <summary>A blow of which nothing landed is answered by a reaction, as <see cref="AnswersAvoided"/> has told. It comes after <see cref="Attacked"/>.</summary>
/// <param name="Outcome">The parts are what it would have done if it had landed.</param>
public readonly record struct BlowAvoided(HarmOutcome Outcome);

/// <summary>Healing landed on the target, even if it was at full life.</summary>
public readonly record struct Healed(HealOutcome Outcome);

/// <summary>The target has another amount of life.</summary>
/// <param name="Before">The life before.</param>
/// <param name="After">The life now.</param>
/// <param name="Source">Who did it, or the default for nobody, as when full life fell.</param>
/// <param name="Reason">What kind of change it was.</param>
public readonly record struct LifeChanged(double Before, double After, EntityId Source, LifeChangeReason Reason);

/// <summary>The target is down now. One that dies at once does not go down before.</summary>
public readonly record struct WentDown(EntityId Source);

/// <summary>The target was down and is up again.</summary>
public readonly record struct Woke(EntityId Source);

/// <summary>The target is dead now.</summary>
/// <param name="Who">Who died, which the rules of the world need to know.</param>
/// <param name="Source">Who did it, or the default for nobody.</param>
public readonly record struct Died(EntityId Who, EntityId Source);

/// <summary>The target was dead and is up again.</summary>
public readonly record struct Revived(EntityId Source);
