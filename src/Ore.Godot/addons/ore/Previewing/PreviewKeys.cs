// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;

namespace Ore.Godot;

/// <summary>What somebody before the window of a <see cref="ScenePreview"/> can do.</summary>
internal enum PreviewAction
{
    PauseOrGoOn,
    StepOn,
    StepBack,
    JumpOn,
    JumpBack,
    JumpOnShort,
    JumpBackShort,
    SlowDown,
    SpeedUp,
    TakeFullSpeed,
    SetLoopEnd,
    LoopRange,
    ToggleFreeCamera,
    ToggleKeys,
}

/// <summary>The keys of a preview: those of mpv for the time, and for the camera those of the editor of Godot.</summary>
internal static class PreviewKeys
{
    // A character counts wherever it lies on a keyboard.
    private static readonly Dictionary<string, PreviewAction> Actions = new(StringComparer.Ordinal)
    {
        ["Space"] = PreviewAction.PauseOrGoOn,
        ["."] = PreviewAction.StepOn,
        [","] = PreviewAction.StepBack,
        ["Right"] = PreviewAction.JumpOn,
        ["Left"] = PreviewAction.JumpBack,
        ["Shift+Right"] = PreviewAction.JumpOnShort,
        ["Shift+Left"] = PreviewAction.JumpBackShort,
        ["["] = PreviewAction.SlowDown,
        ["{"] = PreviewAction.SlowDown,
        ["]"] = PreviewAction.SpeedUp,
        ["}"] = PreviewAction.SpeedUp,
        ["Backspace"] = PreviewAction.TakeFullSpeed,
        ["l"] = PreviewAction.SetLoopEnd,
        ["L"] = PreviewAction.LoopRange,
        ["f"] = PreviewAction.ToggleFreeCamera,
        ["F"] = PreviewAction.ToggleFreeCamera,
        ["?"] = PreviewAction.ToggleKeys,
    };

    /// <summary>The list for the window.</summary>
    public static IReadOnlyList<(string Keys, string Words)> List { get; } =
    [
        ("Space", "pause, go on"),
        (".  ,", "one picture on, back"),
        ("Right  Left", "5 s on, back (with Shift 1 s)"),
        ("[  ]", "half, twice the speed"),
        ("Backspace", "full speed"),
        ("l", "first end of a loop, second end, no loop"),
        ("Shift+L", "loop --from to --to or the last play"),
        ("f", "free camera, camera of the scene"),
        ("Right button", "held: look round, W A S D E Q to move"),
        ("Wheel", "with it: faster, slower"),
        ("?", "this list"),
    ];

    /// <summary>Finds what a key is for.</summary>
    /// <param name="key">The key as it went down.</param>
    /// <param name="action">What it does.</param>
    public static bool TryFind(InputEventKey key, out PreviewAction action)
    {
        action = default;
        // Both together are the right Alt key, with which some keyboards write brackets.
        if (key.MetaPressed || (key.CtrlPressed && !key.AltPressed))
        {
            return false;
        }
        string name = key.Keycode is Key.Space or Key.Backspace ? key.Keycode.ToString()
            : key.Keycode is Key.Left or Key.Right ? $"{(key.ShiftPressed ? "Shift+" : "")}{key.Keycode}"
            : key.Unicode is > 0 and <= char.MaxValue ? ((char)key.Unicode).ToString()
            : "";
        return Actions.TryGetValue(name, out action);
    }

    /// <summary>Whether it goes on while the key is held down.</summary>
    public static bool Repeats(PreviewAction action) => action is >= PreviewAction.StepOn and <= PreviewAction.JumpBackShort;
}
