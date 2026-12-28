// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Narrative.Triggers;

/// <summary>Who has the roles of a trigger, each the default for nobody.</summary>
internal readonly record struct TriggerPeople(EntityId Activator, EntityId Speaker, EntityId Listener)
{
    private const int MostRoles = 3;

    [NoAllocation]
    public static TriggerPeople Find(WorldView world, in TriggerMemory memory) =>
        new(memory.Activator.Find(world), memory.Speaker.Find(world), memory.Listener.Find(world));

    /// <summary>Whether all of these roles have somebody who is still there.</summary>
    [NoAllocation]
    public bool Have(WorldView world, string[] roles)
    {
        for (int index = 0; index < roles.Length; index++)
        {
            EntityId who = roles[index] switch
            {
                LevelTriggers.Activator => Activator,
                LevelTriggers.Speaker => Speaker,
                LevelTriggers.Listener => Listener,
                _ => default,
            };
            if (!world.Exists(who))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>A scope to give back once it is read.</summary>
    [NoAllocation]
    public FactScope Rent(FactNames names, WorldView world)
    {
        Span<(string Role, EntityId Who)> roles = [("", default), ("", default), ("", default)];
        return FactScope.Rent(names, world, roles[..Fill(world, roles)]);
    }

    /// <summary>A scope that a command may keep.</summary>
    [IgnoreAllocation]
    public FactScope Make(FactNames names, WorldView world)
    {
        Span<(string Role, EntityId Who)> roles = new (string, EntityId)[MostRoles];
        return new FactScope(names, world, roles[..Fill(world, roles)]);
    }

    // A role without anybody is left out, so that what needs it is left out too.
    [NoAllocation]
    private int Fill(WorldView world, Span<(string Role, EntityId Who)> roles)
    {
        int count = 0;
        if (world.Exists(Activator))
        {
            roles[count++] = (LevelTriggers.Activator, Activator);
        }
        if (world.Exists(Speaker))
        {
            roles[count++] = (LevelTriggers.Speaker, Speaker);
        }
        if (world.Exists(Listener))
        {
            roles[count++] = (LevelTriggers.Listener, Listener);
        }
        return count;
    }
}
