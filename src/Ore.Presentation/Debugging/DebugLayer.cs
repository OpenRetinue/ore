// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Debugging;

/// <summary>What the debug view looks at.</summary>
/// <param name="Selected">Who is selected, or the default for nobody.</param>
/// <param name="Around">The middle of what is shown.</param>
/// <param name="Radius">How far around it things are shown, in metres.</param>
public readonly record struct DebugFocus(EntityId Selected, Vector3 Around, float Radius);

/// <summary>One kind of thing that the debug view shows, such as paths. It reads the world between steps and changes nothing. A game adds its own by deriving
/// from it.</summary>
/// <param name="name">What it is called, such as for a menu that switches it.</param>
public abstract class DebugLayer(string name)
{
    /// <summary>What it is called.</summary>
    public string Name { get; } = name;

    /// <summary>Whether it is shown. At first it is not.</summary>
    public bool IsOn { get; set; }

    /// <summary>Says what to draw.</summary>
    /// <param name="world">The world after a step.</param>
    /// <param name="focus">What is looked at.</param>
    /// <param name="drawing">Where to add it.</param>
    public abstract void Draw(WorldView world, in DebugFocus focus, DebugDrawing drawing);

    internal static string NameOf(WorldView world, EntityId id) => world.TryGetName(id, out DefinitionId name) ? name.Value : id.ToString();
}
