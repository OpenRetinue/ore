// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;

namespace Ore.Godot;

/// <summary>
/// Pauses the game while anything needs it. Windows that open over each other each take a <see cref="Hold"/> and may close in
/// any order. Nothing else may set <see cref="SceneTree.Paused"/>.
/// </summary>
public sealed class GamePause(SceneTree tree)
{
    private readonly HashSet<PauseHold> _holds = [];
    private bool _isPausedByPlayer;

    /// <summary>Raised after <see cref="IsPaused"/> changed.</summary>
    public event Action? Changed;

    /// <summary>Whether the player or any hold pauses the game.</summary>
    public bool IsPaused => _isPausedByPlayer || IsHeld;

    /// <summary>Whether any hold pauses the game. The game then goes on only once all are released, whatever the player does.</summary>
    public bool IsHeld => _holds.Count > 0;

    /// <summary>Whether the player has paused the game. It stays so while holds come and go.</summary>
    public bool IsPausedByPlayer
    {
        get => _isPausedByPlayer;
        set
        {
            _isPausedByPlayer = value;
            Apply();
        }
    }

    /// <summary>Pauses the game until the result is disposed of. Disposing of it again does nothing.</summary>
    public IDisposable Hold()
    {
        PauseHold hold = new(this);
        _holds.Add(hold);
        Apply();
        return hold;
    }

    /// <summary>Ends every hold and the player's pause. Call it when the game is left, since the pause of the tree outlives a scene.</summary>
    public void Clear()
    {
        _holds.Clear();
        _isPausedByPlayer = false;
        Apply();
    }

    private void Release(PauseHold hold)
    {
        if (_holds.Remove(hold))
        {
            Apply();
        }
    }

    private void Apply()
    {
        if (tree.Paused != IsPaused)
        {
            tree.Paused = IsPaused;
            Changed?.Invoke();
        }
    }

    private sealed class PauseHold(GamePause pause) : IDisposable
    {
        public void Dispose() => pause.Release(this);
    }
}
