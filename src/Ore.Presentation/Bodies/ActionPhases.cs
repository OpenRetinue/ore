// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Presentation.Bodies;

/// <summary>Which of the clips of an <see cref="ActionSet"/> plays.</summary>
public enum ActionPart
{
    /// <summary>The clip that raises the body.</summary>
    Enter,
    /// <summary>The clip that is repeated after that.</summary>
    Hold,
    /// <summary>The clip of the effect.</summary>
    Main,
    /// <summary>The clip that follows it.</summary>
    Recover,
}

/// <summary>Where an action is in its clips.</summary>
/// <param name="Part">Which clip plays.</param>
/// <param name="Seconds">How far it is, for <see cref="ActionPart.Hold"/> with all its repeats.</param>
/// <param name="Rate">How fast it plays, where 1 is its own speed.</param>
public readonly record struct ActionMoment(ActionPart Part, float Seconds, float Rate);

/// <summary>When each clip of an action plays, so that the mark of the clip of the effect falls on the effect and what raises the body comes before.</summary>
public readonly record struct ActionPhases
{
    // A wind-up that is too short to raise the body first is played from the clip of the effect alone.
    private const float LeastSecondsToRaise = 0.1f;

    private readonly ActionTiming _timing;
    private readonly float _mainSeconds;
    private readonly float _mainStart;
    private readonly float _enterSeconds;
    private readonly bool _hasRecover;
    private readonly bool _hasHold;

    /// <param name="action">The action, for its times.</param>
    /// <param name="mainSeconds">The length of the clip of the effect.</param>
    /// <param name="hitAt">Where in it the effect is.</param>
    /// <param name="recoverSeconds">The length of the clip that follows it, or null.</param>
    /// <param name="enterSeconds">The length of the clip that raises the body, or null.</param>
    /// <param name="hasHold">Whether a clip is repeated after that.</param>
    public ActionPhases(in BodyAction action, float mainSeconds, float hitAt, float? recoverSeconds, float? enterSeconds, bool hasHold)
    {
        float start = action.WindUp - hitAt;
        IsRaised = start >= LeastSecondsToRaise && enterSeconds is not null;
        _mainStart = IsRaised ? start : 0;
        (_mainSeconds, _enterSeconds) = (mainSeconds, enterSeconds ?? 0);
        (_hasRecover, _hasHold) = (recoverSeconds is not null, hasHold);
        // The clip shows the blows that come while the action lasts, so it does not wait at the first.
        (float lasts, float recovery) = action.HasLaterBlows ? (0, action.Lasts + action.Recovery) : (action.Lasts, action.Recovery);
        _timing = new ActionTiming(mainSeconds + (recoverSeconds ?? 0), hitAt, action.WindUp - _mainStart, lasts, recovery);
    }

    /// <summary>Whether the body is raised before the clip of the effect.</summary>
    public bool IsRaised { get; }

    /// <summary>Where the action is at a time since it began.</summary>
    public ActionMoment At(float elapsed)
    {
        if (elapsed < _mainStart)
        {
            return _hasHold && elapsed >= _enterSeconds ? new(ActionPart.Hold, elapsed - _enterSeconds, 1) : new(ActionPart.Enter, elapsed, 1);
        }
        float inMain = elapsed - _mainStart;
        float at = _timing.GetPosition(inMain);
        return _hasRecover && at >= _mainSeconds
            ? new(ActionPart.Recover, at - _mainSeconds, _timing.GetRate(inMain))
            : new(ActionPart.Main, at, _timing.GetRate(inMain));
    }
}
