// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Presentation.Selecting;

/// <summary>Tells a click from a drag and from a button that is held. Whatever a press becomes first, it stays until the button is up.
/// </summary>
/// <param name="dragPixels">How far from where it was pressed the pointer has to be for a drag. With infinity nothing is a drag.</param>
/// <param name="holdSeconds">How long the button is down before it is held. With infinity it never is.</param>
public sealed class PressTracker(float dragPixels, float holdSeconds)
{
    private readonly float _dragPixels = Check(dragPixels);
    private readonly float _holdSeconds = Check(holdSeconds);
    private float _seconds;

    /// <summary>Whether the button is down.</summary>
    public bool IsDown { get; private set; }

    /// <summary>What the press is so far, or what the last one was.</summary>
    public PressKind Kind { get; private set; }

    /// <summary>Where the button was pressed, which is one corner of a box.</summary>
    public Vector2 Start { get; private set; }

    /// <summary>Where the pointer is, which is the opposite corner.</summary>
    public Vector2 Position { get; private set; }

    /// <summary>Begins a press at a position. It is a click until it becomes a drag or is held.</summary>
    public void Press(Vector2 position)
    {
        (IsDown, Kind, Start, Position, _seconds) = (true, PressKind.Click, position, position, 0);
    }

    /// <summary>Moves the pointer. A click becomes a drag once the pointer is farther from where it began than the drag distance. It does nothing without a press.</summary>
    public void Move(Vector2 position)
    {
        if (!IsDown)
        {
            return;
        }
        Position = position;
        // From the start and not from the last position, or a slow drag would never be one.
        if (Kind == PressKind.Click && Vector2.Distance(Start, position) > _dragPixels)
        {
            Kind = PressKind.Drag;
        }
    }

    /// <summary>Lets time pass.</summary>
    public void Advance(float seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        if (!IsDown)
        {
            return;
        }
        _seconds += seconds;
        if (Kind == PressKind.Click && _seconds >= _holdSeconds)
        {
            Kind = PressKind.Hold;
        }
    }

    /// <summary>Ends the press.</summary>
    /// <param name="position">Where the pointer is.</param>
    /// <param name="kind">What the press was.</param>
    /// <returns>False if there was none, such as after <see cref="Cancel"/>.</returns>
    public bool TryRelease(Vector2 position, out PressKind kind)
    {
        Move(position);
        kind = Kind;
        bool wasDown = IsDown;
        IsDown = false;
        return wasDown;
    }

    /// <summary>Forgets the press, such as when a window opens under it or the game loses the mouse.</summary>
    public void Cancel() => IsDown = false;

    private static float Check(float limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        return float.IsNaN(limit) ? throw new ArgumentException("A limit is a number.", nameof(limit)) : limit;
    }
}
