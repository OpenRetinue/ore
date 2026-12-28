// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text.Json;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Presentation.Talking;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>Plays one scene for a tool that shows or records it: begins it, counts its seconds, goes on in the talks of the player, and says how it ended.</summary>
/// <remarks>It takes no steps. The host does, and calls <see cref="Follow"/> after each. Seconds are those of the world since the step in which the scene began.</remarks>
public sealed class ScenePlayback : IDisposable
{
    private const float LeastSecondsOfPage = 2;

    // A slow reader.
    private const float LettersPerSecond = 15;

    // A talk can go round without end.
    private const int MostPagesInStep = 100;

    private readonly ScenesView _scenes;
    private readonly DefinitionId _scene;
    private readonly ConversationPresenter? _talks;
    private readonly Func<World, bool> _isReady;
    private readonly List<RunningScene> _running = [];
    private readonly Dictionary<EntityId, string> _roles = [];
    private readonly List<IDisposable> _listening = [];
    private World? _world;
    private EntityId _activator;
    private EntityId _play;
    private long _stepsBefore;
    private long? _began;
    private long? _ended;
    private bool _isRefused;
    private (EntityId Talk, int Pause)? _page;
    private int _stepsOfPage;

    /// <param name="scenes">The scenes that the player sees.</param>
    /// <param name="scene">Which of them.</param>
    /// <param name="talks">The talks of the player, or null. A page goes on after a time by its length, and of its answers the first open one is chosen.</param>
    /// <param name="isReady">Whether all is loaded and awake that the scene needs. It does not begin before that. Without it nothing is waited for.</param>
    public ScenePlayback(ScenesView scenes, DefinitionId scene, ConversationPresenter? talks = null, Func<World, bool>? isReady = null)
    {
        ArgumentNullException.ThrowIfNull(scenes);
        (_scenes, _scene, _talks, _isReady) = (scenes, scene, talks, isReady ?? (static _ => true));
    }

    /// <summary>For how long the world runs before the scene begins, so that people stand and smoke rises in its first second. The scene then begins in the same step, whichever second is wanted.</summary>
    public float SecondsBefore { get; init; }

    /// <summary>Where the scene is played, see <see cref="PlayScene.Origin"/>, or null for where it was written.</summary>
    public PlaceOrigin? Origin { get; init; }

    /// <summary>The seconds of the scene so far, or null before it began. They stay once it has ended.</summary>
    public double? Seconds => _began is { } began && _world is { } world ? (double)((_ended ?? world.Tick) - began) / world.TicksPerSecond : null;

    /// <summary>How the scene ended, or null if it has not, or never began.</summary>
    public SceneEnd? End { get; private set; }

    /// <summary>Whether nothing more comes: the scene has ended or could not begin.</summary>
    public bool IsOver => End is not null || _isRefused;

    /// <summary>Why the scene did not begin or was broken off, or null.</summary>
    public string? Fault { get; private set; }

    /// <summary>Who has or had a role in the scene.</summary>
    public IReadOnlyDictionary<EntityId, string> Roles => _roles;

    /// <summary>Takes a world in which the scene is to be played, in place of the one before.</summary>
    /// <param name="world">The world.</param>
    /// <param name="activator">Who sets the scene off, or the default for nobody.</param>
    public void Begin(World world, EntityId activator = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        Dispose();
        (_world, _activator, _play, _stepsBefore, _began, _ended, _isRefused, _page) = (world, activator, default, 0, null, null, false, null);
        (End, Fault) = (null, null);
        _roles.Clear();
        _listening.Add(world.Events.Listen<SceneEnded>(happened =>
        {
            if (happened.Event.Scene != _scene || _play == default || End is not null)
            {
                return;
            }
            _began ??= happened.Tick;
            _ended = happened.Tick;
            End = happened.Event.How;
            Fault = End == SceneEnd.BrokenOff ? $"broken off: {happened.Event.Why?.Reason ?? "something has ended it"}" : null;
        }));
        _listening.Add(world.Events.Listen<Ended>(happened =>
        {
            // One that has begun ends with the event above, after what it does afterwards.
            if (happened.Rule == _play && _began is null)
            {
                Refuse(happened.Event.Why);
            }
        }));
    }

    /// <summary>Brings it up to date. Call it after each step, once its events are delivered.</summary>
    /// <param name="world">The world, which has to be that of <see cref="Begin"/>.</param>
    /// <param name="isSeen">Whether the step is drawn. A page for which the world stands still is not waited for if nobody sees it, and the seconds of the scene are the same.</param>
    public void Follow(World world, bool isSeen = true)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world != _world || IsOver)
        {
            return;
        }
        if (_play == default)
        {
            if (++_stepsBefore >= SecondsBefore * world.TicksPerSecond && _isReady(world))
            {
                Attach(world);
            }
            else
            {
                return;
            }
        }
        FindRunning(world);
        _began ??= _running.Count > 0 && _running[0].WaitsFor is null ? world.View.Tick : null;
        GoOnInTalk(world, isSeen);
    }

    /// <summary>Tells how the world goes on for a fast-forward to a second, for the host after <see cref="Follow"/>.</summary>
    /// <param name="second">A second of the scene. Below 0 it counts from the step in which the scene is asked for, which comes after <see cref="SecondsBefore"/>.</param>
    public FastForwardPace PaceTo(double second)
    {
        if (_world is not { } world || IsOver || SecondsSoFar(world) >= second)
        {
            return FastForwardPace.Stop;
        }
        return _isReady(world) ? FastForwardPace.Fast : FastForwardPace.Normal;
    }

    /// <summary>Finds what the scene does now, a line for each place at work and for each role.</summary>
    /// <param name="describe">Says what somebody does who has no step, or null for nothing. Without it, whether they stand, move, or are down.</param>
    public IReadOnlyList<string> Describe(Func<World, EntityId, string?>? describe = null)
    {
        if (_world is not { } world)
        {
            return [];
        }
        FindRunning(world);
        List<string> lines = [];
        foreach (RunningScene running in _running)
        {
            foreach ((string role, EntityId who) in running.Cast.OrderBy(static one => one.Key, StringComparer.Ordinal))
            {
                string[] steps = [.. running.Lines.Where(line => IsOf(line, role)).Select(line => $"{Describe(line.Step, role)} ({line.Place})")];
                string does = describe?.Invoke(world, who) ?? (steps.Length > 0 ? string.Join(", ", steps) : DescribeBody(world.View, who));
                lines.Add($"{role}: {does}");
            }
            lines.AddRange(running.Lines
                .Where(line => line.Step.All is null && line.Step.First is null && line.Step.Timeline is null && !running.Cast.Keys.Any(role => IsOf(line, role)))
                .Select(static line => $"{Describe(line.Step, role: null)} ({line.Place})"));
        }
        return lines;
    }

    /// <summary>Stops listening to the world. The scene goes on.</summary>
    public void Dispose()
    {
        foreach (IDisposable listening in _listening)
        {
            listening.Dispose();
        }
        _listening.Clear();
    }

    private void Attach(World world)
    {
        if (world.TryAttach(new Attach(world.Entity, new PlayScene(_scene) { Activator = _activator, Origin = Origin }), out _play, out Refusal? why))
        {
            return;
        }
        Refuse(why);
    }

    private void Refuse(Refusal? why) => (_isRefused, Fault) = (true, $"did not begin: {why?.Reason ?? "something has ended it"}");

    private void FindRunning(World world)
    {
        _scenes.FindRunning(world.View, _running);
        _running.RemoveAll(one => one.Scene != _scene);
        foreach (RunningScene running in _running)
        {
            foreach ((string role, EntityId who) in running.Cast)
            {
                _roles[who] = role;
            }
        }
    }

    // Until it has begun, second 0 is still to come.
    private double SecondsSoFar(World world) =>
        Seconds ?? Math.Min(-0.5 / world.TicksPerSecond, _play == default ? ((double)_stepsBefore / world.TicksPerSecond) - SecondsBefore : 0);

    private void GoOnInTalk(World world, bool isSeen)
    {
        _talks?.Update();
        // No time passes while the player would read, so all pages pass in this step.
        for (int page = 0; !isSeen && page < MostPagesInStep && _talks is { WantsWorldStopped: true, Page: { } open } && GoOnAfter(open); page++)
        {
            world.Land();
            world.Events.Deliver();
            _talks.Update();
        }
        if (_talks?.Page is not { } shown)
        {
            _page = null;
            return;
        }
        if (_page != (shown.Talk, shown.Pause))
        {
            (_page, _stepsOfPage) = ((shown.Talk, shown.Pause), 0);
        }
        if (++_stepsOfPage >= MathF.Max(LeastSecondsOfPage, shown.Text.Length / LettersPerSecond) * world.TicksPerSecond)
        {
            GoOnAfter(shown);
        }
    }

    private bool GoOnAfter(PresentedPage page)
    {
        if (page.Answers.Count == 0)
        {
            return _talks!.GoOn();
        }
        for (int answer = 0; answer < page.Answers.Count; answer++)
        {
            if (page.Answers[answer].IsOpen)
            {
                return _talks!.Answer(answer);
            }
        }
        return false;
    }

    // Whoever is only the target of an order does something else.
    private static bool IsOf(RunningStep line, string role) =>
        line.Actors.Count > 0 ? line.Actors.Contains(role) : line.Step.Command is not null && line.Step.Arguments.Values.Any(value => Names(value, role));

    private static bool Names(JsonElement value, string? role) => value.ValueKind == JsonValueKind.String && value.ValueEquals(role);

    private static string Describe(SceneStep step, string? role) =>
        step.Command is { } command ? string.Join(' ', step.Arguments.Where(one => role is null || !Names(one.Value, role)).Select(static one => $"{one.Key} {one.Value}")
            .Prepend(step.To is { } to ? $"{command} to {to}" : command))
        : step.Attach is { } rule ? $"attaches {rule.GetType().Name}"
        : step.Look is { } look ? $"looks at {look}"
        : step.Fade is { } fade ? $"fades to {fade.To}"
        : step.Light is { } light ? $"light goes to {light.To}"
        : step.Lamp is { } lamp ? lamp.At is { } place ? $"lamp {lamp.Name} at {place}" : $"lamp {lamp.Name} goes out"
        : step.Audio is { } audio ? audio.Sound is { } sound ? $"sound {audio.Name} is {sound}" : $"sound {audio.Name} fades out"
        : step.AudioLevel is { } level ? $"{string.Join(", ", level.Of)} go to {level.Volume}"
        : step.Script is { } script ? script.Weight > 0 ? $"script {script.Name} on {script.Who}" : $"script {script.Name} leaves {script.Who}"
        : step.Gaze is { } gaze ? $"{string.Join(", ", gaze.Who)} look at {gaze.At ?? "nothing"}"
        : step.ReachFor is { } reach ? $"{string.Join(", ", reach.Who)} reach for {reach.At ?? "nothing"}"
        : step.Wait is { } wait ? string.Create(CultureInfo.InvariantCulture, $"waits {wait} s")
        : step.Until is not null ? "waits until a condition holds"
        : step.Signal is { } signal ? $"waits for the signal of {signal}"
        : step.UntilMoment is { } moment ? $"waits for {moment}"
        : step.Hold is { } hold ? $"holds {hold}"
        : "at work";

    private static string DescribeBody(WorldView world, EntityId who) =>
        !world.Exists(who) ? "gone"
        : !world.IsUp(who) ? "down"
        : world.GetVelocity(who).Length() > 0.1f ? "moves"
        : "stands";
}
