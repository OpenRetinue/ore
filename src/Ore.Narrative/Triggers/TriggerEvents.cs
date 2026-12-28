// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Narrative.Triggers;

/// <summary>A trigger has fired and done everything that it does. The world is told.</summary>
/// <param name="World">The entity of the world.</param>
/// <param name="Trigger">The trigger.</param>
/// <param name="Activator">Who set it off, or the default for nobody.</param>
public readonly record struct TriggerFired(EntityId World, DefinitionId Trigger, EntityId Activator);

/// <summary>A trigger is turned on or off. The world is told. What has fired already is still done.</summary>
/// <param name="World">The entity of the world.</param>
/// <param name="Trigger">The trigger.</param>
/// <param name="IsOff">Whether it is off from now on.</param>
public readonly record struct TriggerTurned(EntityId World, DefinitionId Trigger, bool IsOff);

/// <summary>A trigger does one of its actions now. The world is told.</summary>
internal readonly record struct TriggerActs(EntityId World, DefinitionId Trigger, int Action, TriggerPeople People);

/// <summary>A world goes on after a load, and the content of a trigger has changed. The entity of the trigger is told.</summary>
internal readonly record struct TriggerChanged(EntityId Entity);

/// <summary>What happens counts for a trigger from now on. The entity of the trigger is told.</summary>
internal readonly record struct TriggerBegins(EntityId Entity);

/// <summary>It is time for a trigger to look whether it fires, once everybody has crossed in the step. The entity of the trigger is told.</summary>
internal readonly record struct TriggerLooksAgain(EntityId Entity);
