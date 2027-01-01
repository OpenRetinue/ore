// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes;

/// <summary>One step of a scene: an action, or one of the members here. What it attaches lasts as long as the scene.</summary>
public record SceneStep : GameAction
{
    /// <summary>The argument of a command for whoever does it.</summary>
    internal const string Who = "who";

    /// <summary>Goes on after so many seconds.</summary>
    public float? Wait { get; init; }

    /// <summary>Has the camera show this <see cref="Shot"/>, role, thing or point <c>[x, y, z]</c>, a place that is found from others, or one that goes along with somebody, as <c>{ "of": "captain", "bone": "hand-r" }</c> or <c>{ "of": "captain", "forward": 2 }</c>, and goes on after <see cref="Seconds"/>. It stays there until the next of
    /// these steps or the end.</summary>
    [JsonConverter(typeof(NameOrPointJsonConverter))]
    public string? Look { get; init; }

    /// <summary>Where the camera is, written as <see cref="Look"/> but for a shot. Without it and a shot, it looks from where the camera of the player is.</summary>
    [JsonConverter(typeof(NameOrPointJsonConverter))]
    public string? From { get; init; }

    /// <summary>How wide the camera sees from side to side, in degrees. Without it that of the shot counts, or else that of the camera of the player.</summary>
    public float? FieldOfView { get; init; }

    /// <summary>As <see cref="Shot.Roll"/>. Only with <see cref="From"/>.</summary>
    public float? Roll { get; init; }

    /// <summary>What is sharp. Without it that of the shot counts, or else everything is.</summary>
    public SceneFocus? Focus { get; init; }

    /// <summary>How the camera gets there from where it is. Without it, that is a cut.</summary>
    public SceneFlight? Flight { get; init; }

    /// <summary>Lays a colour over the picture, or takes it away. It stays until the next of these steps or the end.</summary>
    public SceneChange? Fade { get; init; }

    /// <summary>Changes the light. It stays so until the next of these steps or the end.</summary>
    public SceneChange? Light { get; init; }

    /// <summary>Has people of the scene look at somebody or something, while they do whatever else they do. The step goes on at once.</summary>
    public StepGaze? Gaze { get; init; }

    /// <summary>Has people of the scene hold a hand to somebody or something, while they do whatever else they do. The step goes on at once.</summary>
    public StepReach? ReachFor { get; init; }

    /// <summary>Lets a script of the game change the pose of somebody of the scene, after the clips and before <see cref="Gaze"/> and <see cref="ReachFor"/>, or tells it something new. It stays until a step with its name takes
    /// its weight to 0, or the end.</summary>
    public StepScript? Script { get; init; }

    /// <summary>Has a lamp in the world, changes it or puts it out. It stays so until the next of these steps with its name or the end.</summary>
    public StepLamp? Lamp { get; init; }

    /// <summary>Has a sound with a name in the world, changes it or fades it out. It stays so until the next of these steps with its name or the end.</summary>
    public StepAudio? Audio { get; init; }

    /// <summary>Turns whole kinds of sounds down, or back up. It stays so until the next of these steps for the same kind or the end.</summary>
    public StepAudioLevel? AudioLevel { get; init; }

    /// <summary>After how many seconds a step with <see cref="Look"/>, <see cref="Fade"/>, <see cref="Light"/>, <see cref="Lamp"/>, <see cref="Audio"/>, <see cref="AudioLevel"/>, <see cref="Script"/>, <see cref="Gaze"/> or <see cref="ReachFor"/> goes on, and at 0 at once. What it shows stays. Without it, the step
    /// waits for its <see cref="Flight"/> or change. There it is a number. For a command it is an argument like any other, in whatever form the command takes.</summary>
    public JsonElement? Seconds { get; init; }

    /// <summary>Goes on once this holds.</summary>
    public Condition? Until { get; init; }

    /// <summary>Goes on once this thing of a level has given a <see cref="Simulation.Triggers.Signal"/>, also if that was earlier in the scene and
    /// this line of steps has not waited for it yet.</summary>
    public DefinitionId? Signal { get; init; }

    /// <summary>Says that this moment of the scene is there, and goes on. It stays there until the scene ends, or until the next round of a <see cref="Repeat"/> that it is in.</summary>
    public string? Moment { get; init; }

    /// <summary>Goes on once this <see cref="Moment"/> is there. With a command or <see cref="GameAction.Attach"/> it ends what that does, as if it had finished.</summary>
    public string? UntilMoment { get; init; }

    /// <summary>Lets whoever has this role go: they obey their own mind, another scene can have them, and this one goes on without them. With the role of
    /// <see cref="SceneDefinition.TakesControl"/> it lets the whole group go.</summary>
    public string? Release { get; init; }

    /// <summary>Gives the camera back to the player before the end, in this way, or with a cut at 0 seconds. The step goes on at once.</summary>
    public SceneFlight? CameraReturns { get; init; }

    /// <summary>Holds whoever has this role from now on: one who was let go, or one with <see cref="SceneRole.Held"/> set to false. If they are not free it tries again for
    /// as long as <see cref="SceneDefinition.Waits"/> says, and fails after that.</summary>
    public string? Hold { get; init; }

    /// <summary>Does these at the same time, and goes on when all have ended.</summary>
    public IReadOnlyList<SceneStep>? All { get; init; }

    /// <summary>Does these at the same time, and goes on when the first is done. The others are stopped.</summary>
    public IReadOnlyList<SceneStep>? First { get; init; }

    /// <summary>Does these one after the other. Inside of <see cref="All"/> or <see cref="First"/> it makes one line of several steps; elsewhere it does as if they were written there.</summary>
    public IReadOnlyList<SceneStep>? Steps { get; init; }

    /// <summary>Does these one after the other, and again and again for as long as <see cref="While"/> holds, or until the scene ends or something around it is over. What they
    /// attach ends with each round, and the moments that they say are taken back before the next.</summary>
    public IReadOnlyList<SceneStep>? Repeat { get; init; }

    /// <summary>Is asked before each round of <see cref="Repeat"/>, also before the first.</summary>
    public Condition? While { get; init; }

    /// <summary>Does what this timeline says, each entry at its time, and goes on after its seconds. Nothing in it is waited for.</summary>
    public PlayedTimeline? Timeline { get; init; }

    /// <summary>Who plays whom in <see cref="Timeline"/>: for a name in it, a role of the scene or a thing of a level. A name that is not here stands for itself.</summary>
    public IReadOnlyDictionary<string, string>? Cast { get; init; }

    /// <summary>Holds when the step does <see cref="Then"/>, and does <see cref="Else"/> when it does not. <see cref="GameAction.Chance"/> can stand in its place.</summary>
    public Condition? If { get; init; }

    /// <summary>What is done when <see cref="If"/> holds, or as often as <see cref="GameAction.Chance"/> says.</summary>
    public IReadOnlyList<SceneStep>? Then { get; init; }

    /// <summary>What is done otherwise.</summary>
    public IReadOnlyList<SceneStep>? Else { get; init; }

    /// <summary>After how many seconds it fails if it has not ended.</summary>
    public float? Within { get; init; }

    /// <summary>Whether it may take as long as it likes.</summary>
    public bool NoLimit { get; init; }

    /// <summary>Whether it is meant to wait long, and is not reported after <see cref="SceneOptions.ReportsWaitAfter"/>. Only for a step without a limit.</summary>
    public bool NoReport { get; init; }

    /// <summary>What follows when the step fails, which is reported in any case.</summary>
    public SceneFailure IfFails { get; init; }

    /// <summary>After how many seconds it tries again when it is refused, or when a walk comes no further, or null for no retry.</summary>
    public float? RetryAfter { get; init; }

    /// <summary>How many times it tries again at most.</summary>
    public int Retries { get; init; } = 3;

    /// <summary>The arguments of its command, also those that a step has as members of its own.</summary>
    internal Dictionary<string, JsonElement> AllArguments
    {
        get
        {
            Dictionary<string, JsonElement> all = new(Arguments, StringComparer.Ordinal);
            AddTo(all, "to", To);
            AddTo(all, "from", From);
            if (Seconds is { } seconds)
            {
                all["seconds"] = seconds;
            }
            return all;

            static void AddTo(Dictionary<string, JsonElement> all, string name, string? member)
            {
                if (member is not null)
                {
                    all[name] = JsonSerializer.SerializeToElement(member);
                }
            }
        }
    }

    /// <summary>What it does to the picture as a whole.</summary>
    internal SceneChange? Change => Fade ?? Light;

    /// <summary>What it has a part of people turn to.</summary>
    internal IStepAim? Aim => (IStepAim?)Gaze ?? ReachFor;

    /// <summary>Where a lamp or a sound is.</summary>
    internal string? PlaceOfNamed => Lamp?.At ?? Audio?.At;

    /// <summary>How long it takes until the picture, a lamp, a sound or the weight of a script is as the step says, or null for a cut of the camera and for any other step.</summary>
    internal float? SecondsOfWay => Flight?.Seconds ?? Change?.Seconds ?? Lamp?.Seconds ?? Audio?.Seconds ?? AudioLevel?.Seconds ?? Script?.Seconds;

    /// <summary>The <see cref="Seconds"/> of a step without a command, or null if it has none or they are no number.</summary>
    internal float? OwnSeconds => Command is null && Seconds is { ValueKind: JsonValueKind.Number } seconds && seconds.TryGetSingle(out float own) ? own : null;

    internal float SecondsUntilNext => OwnSeconds ?? SecondsOfWay ?? 0;

    /// <summary>This step and those in it, but not the entries of a timeline.</summary>
    internal IEnumerable<SceneStep> WithInner() => new[] { All, First, Steps, Repeat, Then, Else }.OfType<IReadOnlyList<SceneStep>>()
        .SelectMany(static inner => inner).SelectMany(static step => step.WithInner()).Prepend(this);

    /// <summary>Those whom its command names in one of its arguments, one or a list, each once. Empty if it has none, or something else there.</summary>
    internal IReadOnlyList<string> GetWho(string name = Who) =>
        !Arguments.TryGetValue(name, out JsonElement who) ? []
        : who.ValueKind == JsonValueKind.String ? [who.GetString()!]
        : who.ValueKind == JsonValueKind.Array && who.EnumerateArray().All(static one => one.ValueKind == JsonValueKind.String) ? [.. who.EnumerateArray().Select(static one => one.GetString()!).Distinct()]
        : [];

    /// <summary>The moments that its places wait for.</summary>
    internal IEnumerable<string> FindMoments() => AllArguments.Values.Select(static one => one.ToString()).Append(Look).Append(Aim?.At).Append(PlaceOfNamed).Concat(Script?.Places.Values.Select(static one => one.ToString()) ?? []).OfType<string>()
        .Select(static text => WrittenPlace.Read(text, PlaceForms.Moment)?.Moment).OfType<string>();
}

/// <summary>What follows when a step of a scene fails. It is reported in any case.</summary>
public enum SceneFailure
{
    /// <summary>The scene goes on with the next step.</summary>
    GoOn,

    /// <summary>The scene is broken off.</summary>
    End,

    /// <summary>For the command <c>walk</c>: whoever finds no way there is put there, and the scene goes on, as after any other failure.</summary>
    Put,
}
