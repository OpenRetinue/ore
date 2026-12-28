// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.AI;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Debugging;

/// <summary>What the one who is selected can see and knows: how far and how wide they look, and where they believe each of the others to be, with how they noticed
/// them and how much of a threat they are. Whoever is out of sight is grey, at the place where they were last known.</summary>
/// <param name="awareness">What actors know of each other.</param>
public sealed class AwarenessLayer(Awareness awareness) : DebugLayer("awareness")
{
    // Enough that a whole turn looks round.
    private const int Corners = 24;
    private const float MarkMeters = 0.25f;

    private static readonly Vector3 Above = new(0, 0.1f, 0), Middle = new(0, 1, 0);
    private static readonly DebugColor View = new(0.9f, 0.9f, 0.4f), Seen = new(1, 0.5f, 0.2f);

    private readonly Awareness _awareness = awareness;
    private readonly List<KnownOther> _known = [];
    private readonly List<EntityId> _rules = [];

    /// <inheritdoc/>
    public override void Draw(WorldView world, in DebugFocus focus, DebugDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(drawing);
        EntityId selected = focus.Selected;
        if (!world.Exists(selected) || !world.TryGetPlace(selected, out _))
        {
            return;
        }
        Vector3 from = world.GetPlace(selected).Position;
        world.FindRules(selected, _rules);
        foreach (EntityId rule in _rules)
        {
            if (world.GetParameters(rule) is Sight sight)
            {
                DrawView(from + Above, world.GetFacing(selected), sight, world.IsAwake(rule) ? View : DebugColor.Grey, drawing);
            }
        }
        _awareness.FindKnown(world, selected, _known);
        foreach (KnownOther known in _known)
        {
            DebugColor color = known.IsSeen ? Seen : DebugColor.Grey;
            Vector3 place = known.Place.Position;
            drawing.Line(from + Middle, place + Middle, color);
            drawing.Circle(place + Above, MarkMeters, color);
            string who = known.Other == default ? "somebody" : NameOf(world, known.Other);
            drawing.Text(place + (2 * Middle), string.Create(CultureInfo.InvariantCulture, $"{who} by {known.How}, threat {known.Threat:0.#}"), color);
        }
    }

    private static void DrawView(Vector3 middle, float facing, Sight sight, DebugColor color, DebugDrawing drawing)
    {
        if (sight.Near > 0)
        {
            drawing.Circle(middle, sight.Near, color);
        }
        if (sight.Angle >= MathF.Tau)
        {
            drawing.Circle(middle, sight.Range, color);
            return;
        }
        Vector3 before = middle;
        for (int corner = 0; corner <= Corners; corner++)
        {
            (float sin, float cos) = MathF.SinCos(facing + (sight.Angle * (((float)corner / Corners) - 0.5f)));
            Vector3 next = middle + (sight.Range * new Vector3(sin, 0, cos));
            drawing.Line(before, next, color);
            before = next;
        }
        drawing.Line(before, middle, color);
    }
}
