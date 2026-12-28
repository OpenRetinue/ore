// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A mechanism of bodies that the rule runner owns. The runner calls each at the same points of a step and of the life of an
/// entity, in the order in which it holds them.</summary>
internal interface IBodyMechanism
{
    /// <summary>Its work in a phase of the step, if it has some there.</summary>
    [NoAllocation]
    void Advance(StepPhase phase);

    /// <summary>After what waited has landed, at the end of a step and outside of one.</summary>
    [NoAllocation]
    void AfterLanding();

    /// <summary>An entity has been removed.</summary>
    void NoteRemoved(EntityId entity);

    /// <summary>An entity has left the active world, or come back to it.</summary>
    void NoteAway(EntityId entity, bool isAway);

    /// <summary>Before the world is saved: writes what it needs into the state, and goes on as a loaded world would.</summary>
    void Cut();

    /// <summary>After a world is loaded: takes up what the state says.</summary>
    void Load();
}
