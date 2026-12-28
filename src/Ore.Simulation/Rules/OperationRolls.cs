// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Combat;

namespace Ore.Simulation.Rules;

/// <summary>What an operation works out its outcome from.</summary>
public readonly ref struct OperationRolls
{
    internal OperationRolls(WorldView world, RandomNumbers random)
    {
        World = world;
        Random = random;
    }

    /// <summary>Reads the state, before anything of the operation is applied.</summary>
    public WorldView World { get; }

    /// <summary>The random numbers of the simulation, which a save keeps.</summary>
    public RandomNumbers Random { get; }

    /// <summary>Asks the rules of whoever is about to be struck whether somebody else takes it, see <see cref="IIntercept"/>. An operation of a game that strikes one target asks it
    /// once, does all to <see cref="Intercepted.Guard"/> then, and tells it by <see cref="OperationEvents.TellIntercepted"/>. Shots and abilities ask by themselves.</summary>
    /// <param name="attack">What is about to strike.</param>
    /// <returns>Who has stepped in, or null for nobody.</returns>
    public Intercepted? AskToIntercept(in ArrivingAttack attack) => World.AskToIntercept(attack, Random);
}
