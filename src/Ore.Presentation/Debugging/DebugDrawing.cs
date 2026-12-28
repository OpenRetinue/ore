// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Debugging;

/// <summary>A colour of a line or a text, each part from 0 to 1.</summary>
/// <param name="Red">How much red.</param>
/// <param name="Green">How much green.</param>
/// <param name="Blue">How much blue.</param>
public readonly record struct DebugColor(float Red, float Green, float Blue)
{
    /// <summary>For what is off, waits or does not count.</summary>
    public static DebugColor Grey { get; } = new(0.55f, 0.55f, 0.55f);
}

/// <summary>A line in the world.</summary>
/// <param name="From">Where it begins.</param>
/// <param name="To">Where it ends.</param>
/// <param name="Color">Its colour.</param>
public readonly record struct DebugLine(Vector3 From, Vector3 To, DebugColor Color);

/// <summary>A text at a place in the world.</summary>
/// <param name="At">Where its middle is.</param>
/// <param name="Text">What it says, for whoever makes the game, so it is not translated.</param>
/// <param name="Color">Its colour.</param>
public readonly record struct DebugText(Vector3 At, string Text, DebugColor Color);

/// <summary>What the debug layers want drawn, in metres and world coordinates. The host only turns it into what its engine draws.</summary>
public sealed class DebugDrawing
{
    // Enough that a circle of some metres looks round.
    private const int Corners = 24;

    private readonly List<DebugLine> _lines = [];
    private readonly List<DebugText> _texts = [];

    /// <summary>The lines, in the order in which they were added.</summary>
    public IReadOnlyList<DebugLine> Lines => _lines;

    /// <summary>The texts, in the order in which they were added.</summary>
    public IReadOnlyList<DebugText> Texts => _texts;

    /// <summary>Takes everything away.</summary>
    public void Clear()
    {
        _lines.Clear();
        _texts.Clear();
    }

    /// <summary>Adds a line.</summary>
    public void Line(Vector3 from, Vector3 to, DebugColor color) => _lines.Add(new(from, to, color));

    /// <summary>Adds a text.</summary>
    public void Text(Vector3 at, string text, DebugColor color) => _texts.Add(new(at, text, color));

    /// <summary>Adds a circle that lies flat.</summary>
    public void Circle(Vector3 middle, float radius, DebugColor color) => Ring(middle, new(radius, 0, 0), new(0, 0, radius), color);

    /// <summary>Adds a sphere, as three circles.</summary>
    public void Sphere(Vector3 middle, float radius, DebugColor color)
    {
        Circle(middle, radius, color);
        Ring(middle, new(radius, 0, 0), new(0, radius, 0), color);
        Ring(middle, new(0, 0, radius), new(0, radius, 0), color);
    }

    /// <summary>Adds the edges of a box.</summary>
    /// <param name="middle">Its middle.</param>
    /// <param name="size">How wide, high and deep it is before it is turned.</param>
    /// <param name="facing">The angle about the vertical that it is turned to.</param>
    /// <param name="color">The colour.</param>
    public void Box(Vector3 middle, Vector3 size, float facing, DebugColor color)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, facing);
        for (int side = 0; side < 4; side++)
        {
            Vector3 one = CornerOf(side), next = CornerOf(side + 1), up = new(0, size.Y / 2, 0);
            Line(middle + one - up, middle + next - up, color);
            Line(middle + one + up, middle + next + up, color);
            Line(middle + one - up, middle + one + up, color);
        }

        Vector3 CornerOf(int side) => Vector3.Transform(
            new((side % 4) is 0 or 3 ? -size.X / 2 : size.X / 2, 0, (side % 4) < 2 ? -size.Z / 2 : size.Z / 2), turn);
    }

    /// <summary>Adds the edges of a volume.</summary>
    /// <param name="shape">Its shape.</param>
    /// <param name="middle">Its middle, also in height.</param>
    /// <param name="color">The colour.</param>
    public void Shape(in VolumeShape shape, Vector3 middle, DebugColor color)
    {
        float radius = shape.Size.X / 2;
        switch (shape.Kind)
        {
            case VolumeShapeKind.Sphere:
                Sphere(middle, radius, color);
                break;
            case VolumeShapeKind.Cylinder:
                Vector3 up = new(0, shape.Size.Y / 2, 0);
                Circle(middle - up, radius, color);
                Circle(middle + up, radius, color);
                foreach (Vector3 side in (ReadOnlySpan<Vector3>)[new(radius, 0, 0), new(-radius, 0, 0), new(0, 0, radius), new(0, 0, -radius)])
                {
                    Line(middle + side - up, middle + side + up, color);
                }
                break;
            default:
                Box(middle, shape.Size, shape.Facing, color);
                break;
        }
    }

    private void Ring(Vector3 middle, Vector3 one, Vector3 other, DebugColor color)
    {
        Vector3 before = middle + one;
        for (int corner = 1; corner <= Corners; corner++)
        {
            (float sin, float cos) = MathF.SinCos(corner * MathF.Tau / Corners);
            Vector3 next = middle + (one * cos) + (other * sin);
            Line(before, next, color);
            before = next;
        }
    }
}
