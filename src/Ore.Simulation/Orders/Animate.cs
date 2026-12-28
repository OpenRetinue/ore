// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>An order to stand there and play a clip, which ends when its seconds are over, whatever the picture shows, unless it <see cref="KeepsPose"/>. Content calls it <c>ore:animate</c>.</summary>
/// <param name="Clip">What the clip is called where bodies are shown.</param>
/// <param name="Seconds">How long the clip takes once at the speed 1, above 0.</param>
public sealed record Animate(string Clip, float Seconds) : RuleParameters
{
    /// <summary>How often it plays, 1 or more, or null for once.</summary>
    public float? Times { get; init; }

    /// <summary>Whether it plays until something ends the order. Then there is no <see cref="Times"/>.</summary>
    public bool Loops { get; init; }

    /// <summary>Whether the last pose stays when the clip is over, until something ends the order. Whoever attached it hears <see cref="StartedRuleDone"/> then. It does not
    /// go with <see cref="Loops"/>.</summary>
    public bool KeepsPose { get; init; }

    /// <summary>The second of the clip at which it begins, from 0 to below <see cref="Seconds"/>. When it begins anew, it begins at 0.</summary>
    public float StartAt { get; init; }

    /// <summary>How many seconds of the clip pass in one second, above 0.</summary>
    public float Speed { get; init; } = 1;

    /// <summary>Which second of the clip is shown when, or null for one after another. It takes the place of <see cref="StartAt"/>, <see cref="Speed"/>, <see cref="Times"/> and <see cref="Loops"/>, and the
    /// clip is over at its end.</summary>
    public TimeWarp? TimeWarp { get; init; }

    /// <summary>How many seconds the body takes into the clip from the pose before it, 0 or more, or null for what the host does without. It is only shown.</summary>
    public float? BlendInSeconds { get; init; }

    /// <summary>How many seconds the body takes from its last pose back to how it stands, 0 or more, or null for what the host does without. The order is over before that. It is only shown.</summary>
    public float? BlendOutSeconds { get; init; }

    internal float RoundSeconds => Seconds / Speed;

    internal float PlayedSeconds => TimeWarp?.Seconds ?? ((Seconds * (Times ?? 1)) - StartAt) / Speed;

    internal float TotalSeconds => Loops || KeepsPose ? float.PositiveInfinity : PlayedSeconds;

    /// <summary>The clip of an order that keeps its pose, after some seconds or, with null, when it is over.</summary>
    internal CurrentClip At(double? played, float step)
    {
        if (played < PlayedSeconds)
        {
            return AfterSeconds((float)played.Value, step);
        }
        float part = (Times ?? 1) % 1;
        return new CurrentClip(Clip, RoundSeconds, TimeWarp?.Last ?? (part == 0 ? RoundSeconds : part * RoundSeconds)) { Speed = Speed, IsOver = true, BlendInSeconds = BlendInSeconds, BlendOutSeconds = BlendOutSeconds };
    }

    /// <summary>The clip some seconds after the order has begun, or after any of the rounds of one that <see cref="Loops"/>, since each is as long.</summary>
    internal CurrentClip AfterSeconds(float played, float step) => new(Clip, RoundSeconds, TimeWarp?.GetClipSeconds(played) ?? ((played + (StartAt / Speed)) % RoundSeconds))
    {
        Speed = Speed,
        Rate = TimeWarp is { } warp ? (warp.GetClipSeconds(played + step) - warp.GetClipSeconds(played)) / step : 1,
        Loops = Loops,
        BlendInSeconds = BlendInSeconds,
        BlendOutSeconds = BlendOutSeconds,
    };
}

/// <summary>A clip that somebody plays by an order, see <see cref="Animate"/>.</summary>
/// <param name="Name">What it is called where bodies are shown.</param>
/// <param name="Seconds">How long it takes once, at its speed. Then it begins anew, for as long as it is given.</param>
/// <param name="Elapsed">The seconds since it began this time, or since it would have, for one that did not begin with its first pose. With a <see cref="Animate.TimeWarp"/> it is the second of the clip.</param>
public readonly record struct CurrentClip(string Name, float Seconds, float Elapsed)
{
    /// <summary>How much faster it plays than content says that the clip is, see <see cref="Animate.Speed"/>.</summary>
    public float Speed { get; init; } = 1;

    /// <summary>How fast <see cref="Elapsed"/> goes on until the next step, which is other than 1 only with a <see cref="Animate.TimeWarp"/>.</summary>
    public float Rate { get; init; } = 1;

    /// <summary>Whether it stays at <see cref="Elapsed"/>, see <see cref="Animate.KeepsPose"/>.</summary>
    public bool IsOver { get; init; }

    /// <summary>Whether it plays until something ends it, see <see cref="Animate.Loops"/>.</summary>
    public bool Loops { get; init; }

    /// <summary>How many seconds the way into it takes, see <see cref="Animate.BlendInSeconds"/>.</summary>
    public float? BlendInSeconds { get; init; }

    /// <summary>How many seconds the way out of it takes, see <see cref="Animate.BlendOutSeconds"/>.</summary>
    public float? BlendOutSeconds { get; init; }
}

internal enum AnimateTimer
{
    /// <summary>A clip that loops begins anew.</summary>
    Again,

    /// <summary>A clip whose pose stays is over.</summary>
    Over,
}

internal sealed class AnimateRule(StackId line, ConditionKind animated) : Rule<Animate>, IReactTo<Attached>, IReactToTimer<AnimateTimer>
{
    private readonly StackId _line = line;
    private readonly ConditionKind _animated = animated;

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(Animate parameters) => Lifetime.UntilDown;

    protected internal override StackId? GetStack(Animate parameters) => _line;

    protected internal override IEnumerable<Claim> GetClaims(Animate parameters, EntityId owner) => [_animated.On(owner)];

    protected internal override float GetDuration(Animate parameters) => parameters.TotalSeconds;

    // Nothing but the time of the timer is read, which says how far the clip has come, also after a load.
    public void React(RuleContext rule, in Attached happened)
    {
        if (Parameters(rule).Loops)
        {
            rule.StartTimer(AnimateTimer.Again, Parameters(rule).RoundSeconds, repeat: true);
        }
        else if (Parameters(rule).KeepsPose)
        {
            rule.StartTimer(AnimateTimer.Over, Parameters(rule).PlayedSeconds);
        }
    }

    public void ReactToTimer(RuleContext rule, AnimateTimer timer, int times)
    {
        if (timer == AnimateTimer.Over)
        {
            rule.TellDone();
        }
    }

    protected internal override string? FindFault(Animate parameters) =>
        string.IsNullOrEmpty(parameters.Clip) || !(parameters.Seconds > 0) || parameters.Times < 1 ? "It has a 'clip', 'seconds' above 0 and 'times' of 1 or more."
            : !(parameters.StartAt >= 0 && parameters.StartAt < parameters.Seconds) || !(parameters.Speed > 0 && float.IsFinite(parameters.Speed)) ? "'startAt' is within the 'seconds' of the clip, and 'speed' is above 0."
            : FindFault(parameters.TimeWarp, parameters.Seconds, parameters.Loops || parameters.Times is not null || parameters.StartAt != 0 || parameters.Speed != 1) is { } fault ? fault
            : parameters.BlendInSeconds is { } blendIn && !(blendIn >= 0 && float.IsFinite(blendIn)) ? "'blendInSeconds' is 0 or more."
            : parameters.BlendOutSeconds is { } blendOut && !(blendOut >= 0 && float.IsFinite(blendOut)) ? "'blendOutSeconds' is 0 or more."
            : FindFault(parameters.Loops, parameters.Times is not null, parameters.KeepsPose);

    internal static string? FindFault(TimeWarp? warp, float? seconds, bool hasOtherTimes) =>
        warp is null ? null
            : hasOtherTimes ? "'timeWarp' goes without 'startAt', 'speed', 'times' and 'loops'."
            : warp.Last > seconds ? "'timeWarp' stays within the 'seconds' of the clip."
            : null;

    internal static string? FindFault(bool loops, bool hasTimes, bool keepsPose) =>
        loops && hasTimes ? "What 'loops' has no 'times'."
            : loops && keepsPose ? "What 'loops' has no last pose, so it goes without 'keepsPose'."
            : null;
}
