// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Presentation.Talking;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>How the world goes on after a step of a fast-forward.</summary>
public enum FastForwardPace
{
    /// <summary>The fast-forward is over, and no other step is taken in this frame.</summary>
    Stop,

    /// <summary>At its own speed, since something is loaded in real time.</summary>
    Normal,

    /// <summary>With as many steps as a frame has time for.</summary>
    Fast,
}

/// <summary>Decides how long a scene is fast-forwarded: until the player has the control again or has to choose an answer. Nothing of the scene is left out. The lines of the
/// player's talk go on by themselves.</summary>
/// <remarks>It takes no steps. The host does, and calls <see cref="Follow"/> after each.</remarks>
public sealed class SceneFastForward
{
    private readonly ScenesView _scenes;
    private readonly Func<WorldView, IReadOnlyList<EntityId>> _findParty;
    private readonly Action<string> _warn;
    private readonly ConversationPresenter? _talks;
    private readonly Func<World, bool> _isReady;
    private long? _began;

    /// <param name="scenes">The scenes that the player sees.</param>
    /// <param name="findParty">Finds the members of the party.</param>
    /// <param name="warn">Writes a line to the log, for a scene that does not give the control back in time.</param>
    /// <param name="talks">The talks of the player, whose lines it goes on after. It has to be attached to the same world.</param>
    /// <param name="isReady">Whether all is loaded and awake where the party is or arrives. The world runs at its own speed until then. Without it nothing is waited for.</param>
    public SceneFastForward(
        ScenesView scenes,
        Func<WorldView, IReadOnlyList<EntityId>> findParty,
        Action<string> warn,
        ConversationPresenter? talks = null,
        Func<World, bool>? isReady = null)
    {
        ArgumentNullException.ThrowIfNull(scenes);
        ArgumentNullException.ThrowIfNull(findParty);
        ArgumentNullException.ThrowIfNull(warn);
        (_scenes, _findParty, _warn, _talks, _isReady) = (scenes, findParty, warn, talks, isReady ?? (static _ => true));
    }

    /// <summary>For how long at most, in the time of the world. A scene that takes longer has a fault, and is named in the log.</summary>
    public float MostSeconds { get; init; } = 120;

    /// <summary>Tells whether there is something to fast-forward: a scene holds the party, and the player has no answer to choose.</summary>
    public bool CanBegin(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _talks?.Update();
        return _talks?.Page is not { Answers.Count: > 0 } && _scenes.HasNoControl(world.View, _findParty(world.View));
    }

    /// <summary>Begins if <see cref="CanBegin"/> says so. The host is then given <see cref="Follow"/>.</summary>
    public bool TryBegin(World world)
    {
        if (!CanBegin(world))
        {
            return false;
        }
        _began = world.View.Tick;
        return true;
    }

    /// <summary>Goes on after a line and says how the world goes on. Call it after each step, once its events are delivered.</summary>
    public FastForwardPace Follow(World world)
    {
        if (_began is not { } began || !CanBegin(world))
        {
            _began = null;
            return FastForwardPace.Stop;
        }
        if (world.View.Tick - began >= MostSeconds * world.View.TicksPerSecond)
        {
            _began = null;
            _warn(string.Create(
                CultureInfo.InvariantCulture,
                $"The fast-forward ends after {MostSeconds} s, since the party is still held. These scenes run: {string.Join(", ", _scenes.FindRunning(world.View))}."));
            return FastForwardPace.Stop;
        }
        _talks?.GoOn();
        return _isReady(world) ? FastForwardPace.Fast : FastForwardPace.Normal;
    }
}
