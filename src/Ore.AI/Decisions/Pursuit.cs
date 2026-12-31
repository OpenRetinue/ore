// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>An attack by own choice that leads away from where somebody belongs.</summary>
/// <param name="Actor">Who attacks.</param>
/// <param name="Target">Whom.</param>
/// <param name="Anchor">Where the actor belongs now, see <see cref="DecisionContext.TryGetAnchor"/>. On the way to the place of a <see cref="Routines.Routine"/>, it is where the fight found
/// them.</param>
/// <param name="Distance">How far apart the two are, in metres.</param>
/// <param name="Threat">How much of a threat the target is.</param>
public readonly record struct Pursuit(EntityId Actor, EntityId Target, NavigationPlace Anchor, float Distance, double Threat)
{
    /// <summary>Whether the attack would begin now. Otherwise it is under way.</summary>
    public bool IsBeginning { get; init; }

    /// <summary>Whether the target walks or is steered, and faces away from the actor. So a leash can let go of whoever runs, and not of whoever stands and
    /// fights, however far that has led. It is worked out each time it is read, from the world as it is then.</summary>
    public bool WalksAway
    {
        get
        {
            if (World is not { } world || Target == default || !world.Exists(Target) || world.IsAway(Target) || !world.TryGetPlace(Target, out _)
                || world.IsFacing(Target, world.GetPlace(Actor).Position, MathF.PI / 2))
            {
                return false;
            }
            using RentedList<EntityId> rules = new();
            world.FindRules(Target, rules.List);
            foreach (EntityId rule in rules.List)
            {
                if (world.GetParameters(rule) is Walk or Steer)
                {
                    return true;
                }
            }
            return false;
        }
    }

    internal WorldView? World { get; init; }
}
