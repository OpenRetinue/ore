// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Staging;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Presentation.Cues;

/// <summary>Turns the events of a world into moments, chooses what to show for each and hands it on. An event is told with the kind and
/// the place that it needs, since its owner may be gone when it is shown.</summary>
/// <param name="cues">Chooses.</param>
/// <param name="where">Where somebody is, if that is known. A host asks the node of a body, which stays until the events of its last
/// step are told.</param>
/// <param name="kindOf">What somebody is, for <c>against</c>, or which shot it is, for <c>of</c>, or the default.</param>
/// <param name="play">Gets each moment with what was chosen for it, unless nothing was.</param>
public sealed class CueEvents(Cues cues, Func<EntityId, Vector3?> where, Func<WorldView, EntityId, DefinitionId> kindOf, Action<CueMoment, CueChoice> play) : IDisposable
{
    /// <summary>The moments that <see cref="Attach"/> tells.</summary>
    public static IReadOnlySet<string> Moments { get; } = new HashSet<string>(StringComparer.Ordinal) { "ability.started", "harmed", "struck", "deflected", "bounced", "died" };

    private readonly List<IDisposable> _listening = [];
    private (long Tick, int Count) _sounds;

    /// <summary>Listens for the moments that the engine tells of, until <see cref="Dispose"/>: <c>ability.started</c>, <c>harmed</c> (by a rule, as a beat of poison), <c>struck</c> (a blow that hit, also a staged one), <c>deflected</c> (a shot that somebody turned away, where the shot was, or a staged blow that is stopped), <c>bounced</c> (a shot or a falling prop of a scene off a wall or the ground, where it was) and <c>died</c>. A sound that content
    /// asks for with <c>play_sound</c> is played too, without a cue, with the volume and pitch that are drawn for it. It adds to what is listened to: call <see cref="Dispose"/> before it is given another world.</summary>
    public void Attach(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        Listen<AbilityStarted>(world, happened => new CueMoment("ability.started", happened.Event.User, where(happened.Event.User), Of: happened.Event.Ability));
        Listen<Harmed>(world, happened => new CueMoment(
            "harmed",
            happened.Target,
            where(happened.Target),
            By: MostHarmful(happened.Event.Outcome),
            Against: kindOf(world.View, happened.Target)));
        Listen<Struck>(world, happened => new CueMoment(
            "struck",
            happened.Target,
            where(happened.Target),
            By: MostHarmful(happened.Event.Outcome),
            Against: kindOf(world.View, happened.Target)));
        ListenIf<StagedEnd>(
            world,
            static happened => happened.Event.Outcome is StagedOutcome.Hit or StagedOutcome.Blocked or StagedOutcome.Returned,
            happened => happened.Event.Outcome == StagedOutcome.Hit
                ? new CueMoment("struck", happened.Target, where(happened.Target), By: happened.Event.Kind, Against: kindOf(world.View, happened.Target))
                : new CueMoment("deflected", happened.Target, happened.Event.Point, Against: kindOf(world.View, happened.Target)));
        // The shot and its shooter are told too.
        ListenIf<ProjectileDeflected>(
            world,
            static happened => happened.Target == happened.Event.By,
            happened => new CueMoment("deflected", happened.Event.By, happened.Event.Point, Against: kindOf(world.View, happened.Event.By)));
        // Whom the shot is aimed at is told too.
        ListenIf<ProjectileBounced>(
            world,
            static happened => happened.Target == happened.Event.Projectile,
            happened => new CueMoment("bounced", happened.Event.Projectile, happened.Event.Point, Of: kindOf(world.View, happened.Event.Projectile)));
        Listen<PropBounced>(world, happened => new CueMoment("bounced", happened.Event.Prop, happened.Event.Point, Of: happened.Event.What));
        _listening.Add(world.Events.Listen<SoundPlayed>(happened =>
        {
            (EntityId at, string sound, Vector3? point) = happened.Event;
            _sounds = (happened.Tick, happened.Tick == _sounds.Tick ? _sounds.Count + 1 : 0);
            CueChannel channel = new(sound) { Volume = Draw(happened.Event.Volume, sound, "volume"), Pitch = Draw(happened.Event.Pitch, sound, "pitch") };
            bool isOfNobody = at == world.Entity;
            play(new CueMoment("sound", isOfNobody ? default : at, isOfNobody ? point : where(at)), new CueChoice(null, channel, null));
        }));
        Listen<Died>(world, happened => new CueMoment("died", happened.Event.Who, where(happened.Event.Who), Against: kindOf(world.View, happened.Event.Who)));
    }

    // From what the sound is and when, so a scene played again from the same state sounds the same, and the random numbers of the world are left alone.
    private float Draw(in NumberRange range, string sound, string what)
    {
        if (range.Least == range.Most)
        {
            return range.Least;
        }
        Span<char> when = stackalloc char[40];
        when.TryWrite(CultureInfo.InvariantCulture, $"{_sounds.Tick} {_sounds.Count} ", out int length);
        ulong hash = StableHash.Add(StableHash.Add(StableHash.Of(when[..length]), sound), what);
        return range.At(hash / (float)ulong.MaxValue);
    }

    /// <summary>Listens for one more kind of event, which a game describes as a moment. It stops with <see cref="Dispose"/>.</summary>
    public void Listen<TEvent>(World world, Func<WorldEvent<TEvent>, CueMoment> describe)
        where TEvent : struct
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(describe);
        ListenIf(world, static _ => true, describe);
    }

    private void ListenIf<TEvent>(World world, Func<WorldEvent<TEvent>, bool> isMeant, Func<WorldEvent<TEvent>, CueMoment> describe)
        where TEvent : struct =>
        _listening.Add(world.Events.Listen<TEvent>(happened =>
        {
            if (!isMeant(happened))
            {
                return;
            }
            CueMoment moment = describe(happened);
            CueChoice choice = cues.Choose(moment);
            if (choice.Clip is not null || choice.Sound is not null || choice.Effect is not null)
            {
                play(moment, choice);
            }
        }));

    /// <summary>Stops all that was listened to, by <see cref="Attach"/> and <see cref="Listen"/>.</summary>
    public void Dispose()
    {
        foreach (IDisposable listener in _listening)
        {
            listener.Dispose();
        }
        _listening.Clear();
    }

    private static DefinitionId MostHarmful(HarmOutcome outcome)
    {
        DefinitionId kind = default;
        double most = double.NegativeInfinity;
        foreach (HarmPart part in outcome.Parts)
        {
            if (part.Left > most)
            {
                (kind, most) = (part.Kind, part.Left);
            }
        }
        return kind;
    }
}
