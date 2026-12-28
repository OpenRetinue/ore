// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>How the orders of a game work.</summary>
public sealed record OrderOptions
{
    /// <summary>The line that all orders of an actor are in, also those of the game, so that each takes the place of the one before.
    /// </summary>
    public required StackId Line { get; init; }

    internal const int UsualMostSteps = 8;

    /// <summary>How many orders of a player one may have in the line, with the one under way. With 1 none can be added. It is 8 until it is set.</summary>
    public int MostSteps { get; init; } = UsualMostSteps;

    /// <summary>What becomes of the steps after one that fails.</summary>
    public FailedStep WhenAStepFails { get; init; }

    /// <summary>Whether an ability that repeats goes on before a step until its target is dead or gone. Otherwise it is used once more at most, as before any other order that
    /// waits, see <see cref="Abilities.UseAbility.RepeatsInFront"/>. One that is aimed at a place or at oneself has no such end, and does so always.</summary>
    public bool RepeatsBeforeAStep { get; init; } = true;

    /// <summary>The most that all who attack somebody may count for together, see <see cref="Approach.AttackWeight"/>. Without this there is no limit.
    /// </summary>
    public Func<WorldView, EntityId, double>? AttackLimit { get; init; }

    /// <summary>How far beyond their reach somebody claims their turn to attack and their place at the target, in metres, for all whose <see cref="ApproachStyle.ClaimDistance"/> does
    /// not say. Until then they walk up without either. Whoever gets a metre farther away than that gives both back. With null they claim as they set out, however far that is.</summary>
    public float? ClaimDistance { get; init; } = 3;

    /// <summary>How fast somebody walks whom the command <c>walk</c> gives no speed, in metres per second and above 0. Without this the command needs one.</summary>
    public Func<WorldView, EntityId, float>? GetSpeed { get; init; }
}
