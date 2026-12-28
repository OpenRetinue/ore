// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Orders;

namespace Ore.Presentation.Bodies;

/// <summary>A clip and how fast the body that it shows moves in it.</summary>
public sealed record ClipSpeed
{
    /// <summary>The name of the clip.</summary>
    public required string Clip { get; init; }

    /// <summary>The metres in a second that the body moves while the clip runs at its own rate, at the size of the model.</summary>
    public required float Speed { get; init; }

    /// <summary>The seconds of the clip in which a foot comes down, rising. Without them the clip says nothing of its steps.</summary>
    public IReadOnlyList<float> StepsAt { get; init; } = [];

    /// <summary>Counts the steps between two moments that are less than a cycle apart, the first left out and the second not.</summary>
    /// <param name="clipSeconds">How long the clip is.</param>
    /// <param name="before">How much of the cycle was over, from 0 to 1.</param>
    /// <param name="now">How much is over now. Less than before means that a new cycle has begun.</param>
    public int CountSteps(float clipSeconds, float before, float now)
    {
        int steps = 0;
        for (int step = 0; step < StepsAt.Count; step++)
        {
            float at = StepsAt[step] / clipSeconds % 1;
            steps += (now < before ? at > before || at <= now : at > before && at <= now) ? 1 : 0;
        }
        return steps;
    }
}

/// <summary>A clip of an action, and where in it the effect is.</summary>
public sealed record ActionClip
{
    /// <summary>The name of the clip.</summary>
    public required string Clip { get; init; }

    /// <summary>The second of the clip in which the blow lands, the arrow leaves or the spell is let go.</summary>
    public required float HitAt { get; init; }

    /// <summary>The clip that follows it, from the pose in which it ends back to standing, or null if it comes back by itself. Both fill the recovery together.</summary>
    public string? Recover { get; init; }
}

/// <summary>A clip of a jump, and where in it the takeoff and the landing are. What comes before and after them is for a <see cref="JumpTo"/> that has them stand there.</summary>
[ShortForm("clip")]
public sealed record JumpClip
{
    /// <summary>The name of the clip.</summary>
    public required string Clip { get; init; }

    /// <summary>The second of the clip in which the feet leave the ground. At 0 the clip has nothing for the wind-up.</summary>
    public float TakeoffAt { get; init; }

    /// <summary>The second of the clip in which the feet are on the ground again, or null for its end, and then the clip has nothing for the recovery.</summary>
    public float? LandingAt { get; init; }

    /// <summary>What is wrong with a clip of so many seconds, or null.</summary>
    public string? FindFault(float seconds = float.PositiveInfinity) =>
        !(TakeoffAt >= 0) || !(TakeoffAt < (LandingAt ?? seconds)) || LandingAt > seconds
            ? $"The takeoff of '{Clip}' is at 0 seconds or later and before the landing, and both are within the clip." : null;

    /// <summary>Finds what the clip shows in a part of a jump, each of which is fitted to its own time, or null if it has nothing for that part.</summary>
    /// <param name="stage">The part.</param>
    /// <param name="seconds">How long the clip is.</param>
    /// <returns>The second of the clip at which the part begins, and the one at which it ends.</returns>
    public (float From, float To)? FindPart(JumpStage stage, float seconds)
    {
        float landing = Math.Min(LandingAt ?? seconds, seconds);
        float takeoff = Math.Clamp(TakeoffAt, 0, landing);
        (float from, float to) = stage switch
        {
            JumpStage.WindUp => (0, takeoff),
            JumpStage.InTheAir => (takeoff, landing),
            _ => (landing, seconds),
        };
        return stage == JumpStage.InTheAir || to > from ? (from, to) : null;
    }
}

/// <summary>The clips of an action by its kind, which can raise the body before the effect and hold it there.</summary>
public sealed record ActionSet
{
    /// <summary>The clips of the effect, which it uses in turns.</summary>
    public IReadOnlyList<ActionClip> Clips { get; init; } = [];

    /// <summary>The clip that raises the body, such as for a spell. It begins with the wind-up and goes on until the clip of the effect has to begin.
    /// A wind-up that is too short for it leaves it out.</summary>
    public string? Enter { get; init; }

    /// <summary>The clip that is repeated after the one that raises the body, until the clip of the effect begins.</summary>
    public string? Hold { get; init; }
}

/// <summary>The clips of a body for one way of standing, which comes from what it wears or holds. Those that it has none of are left out: it
/// then stays as it is.</summary>
public sealed record BodyStance
{
    /// <summary>The marks of the items that give the body this stance when it holds one. A stance with none is the one for when nothing that it holds
    /// has a mark that another stance names.</summary>
    public IReadOnlyList<DefinitionId> Marks { get; init; } = [];

    /// <summary>The bone, by the mark of an item, that the item is held in.</summary>
    public IReadOnlyDictionary<string, string> Holds { get; init; } = new Dictionary<string, string>();

    /// <summary>Finds the bone in which an item with these marks is held, or null.</summary>
    public string? FindHold(IReadOnlyList<DefinitionId> marks) => marks.Select(mark => Holds.GetValueOrDefault(mark.Value)).FirstOrDefault(static bone => bone is not null);

    /// <summary>The clip that is played while the body stands still.</summary>
    public required string Idle { get; init; }

    /// <summary>The clip for walking, and the speed that it moves the body at.</summary>
    public required ClipSpeed Walk { get; init; }

    /// <summary>The clip for running, and the speed that it moves the body at. Without it the walk goes faster.</summary>
    public ClipSpeed? Run { get; init; }

    /// <summary>The clip for moving faster than running, such as in a charge, and the speed that it moves the body at. Without it the run goes faster. It needs a run.</summary>
    public ClipSpeed? Sprint { get; init; }

    /// <summary>The clip for walking backward while the body faces something. Without it the clips of going forward are played in reverse.</summary>
    public ClipSpeed? WalkBack { get; init; }

    /// <summary>The clip for walking to its left while it faces something. Without it <see cref="WalkRight"/> is played in reverse.</summary>
    public ClipSpeed? WalkLeft { get; init; }

    /// <summary>The clip for walking to its right while it faces something. Without it <see cref="WalkLeft"/> is played in reverse.</summary>
    public ClipSpeed? WalkRight { get; init; }

    /// <summary>The clips of its actions, which it uses in turns, when no kind below fits the ability.</summary>
    public IReadOnlyList<ActionClip> Attack { get; init; } = [];

    /// <summary>The clips of the actions by the id or a mark of the ability, the id before the marks in the order that the ability has them.</summary>
    public IReadOnlyDictionary<string, ActionSet> Actions { get; init; } = new Dictionary<string, ActionSet>();

    /// <summary>The clip of falling, which is played once and held. After that it lies.</summary>
    public string? Dead { get; init; }

    /// <summary>The clip of getting up from lying, also after a throw.</summary>
    public string? GetUp { get; init; }

    /// <summary>The clip of being thrown, which is fitted to the time that it is in the air.</summary>
    public string? Thrown { get; init; }

    /// <summary>The clip of being held in the air, which is repeated. Without it the body shows the middle of <see cref="Thrown"/>.</summary>
    public string? Aloft { get; init; }

    /// <summary>The clip of a jump, from the takeoff until the landing, which is fitted to the time that it is in the air. It can have a part for before and after that too. Without it a jump shows
    /// <see cref="Thrown"/>.</summary>
    public JumpClip? Jump { get; init; }

    /// <summary>The clip of landing after a jump. A recovery for which <see cref="Jump"/> has a part goes without it.</summary>
    public string? Land { get; init; }

    /// <summary>The clips that cues ask for, by the name of the cue's clip: being struck, for one.</summary>
    public IReadOnlyDictionary<string, string> Reactions { get; init; } = new Dictionary<string, string>();

    /// <summary>Finds the names of all clips that the stance names, some of them more than once.</summary>
    public IEnumerable<string> FindClips() => new[] { Idle, Walk.Clip, Run?.Clip }
        .Concat(Attack.SelectMany(static action => new[] { action.Clip, action.Recover }))
        .Concat(Actions.Values.SelectMany(static set => set.Clips.SelectMany(static action => new[] { action.Clip, action.Recover }).Append(set.Enter).Append(set.Hold)))
        .Concat([Sprint?.Clip, WalkBack?.Clip, WalkLeft?.Clip, WalkRight?.Clip, Dead, GetUp, Thrown, Aloft, Jump?.Clip, Land, .. Reactions.Values])
        .OfType<string>();
}

/// <summary>How a kind of body is shown: its model, its size, and its clips by stance. The names are those of the host.</summary>
public sealed record BodyDefinition : IDefinition
{
    /// <summary>The name of the kind of body, by which a game looks it up.</summary>
    public required DefinitionId Id { get; init; }

    /// <summary>The model, as the host names it.</summary>
    public required string Scene { get; init; }

    /// <summary>How high the body is drawn, in metres. The model is scaled to it.</summary>
    public required float Height { get; init; }

    /// <summary>Whether the clips are those of the model's own scene, as for an animal with a skeleton of its own, and not those that the bodies share.</summary>
    public bool OwnClips { get; init; }

    /// <summary>The bones with which it looks at somebody or something, or null if it does not.</summary>
    public GazeDefinition? Gaze { get; init; }

    /// <summary>The arms with which it reaches for somebody or something, or null if it does not.</summary>
    public ArmsDefinition? Arms { get; init; }

    /// <summary>The bones with which it turns its legs to where it goes while it faces something else, or null if it does not.</summary>
    public StrafeDefinition? Strafe { get; init; }

    /// <summary>The stances by name, in the order that <see cref="FindStance"/> tries them.</summary>
    public required OrderedDictionary<string, BodyStance> Stances { get; init; }

    /// <summary>Finds the stance that fits what a body holds: the first stance in the order of the definition that has the mark of one of the items, and
    /// else the first that has no marks.</summary>
    public string FindStance(IReadOnlyList<HeldThing>? held)
    {
        string? fallback = null;
        foreach ((string name, BodyStance stance) in Stances)
        {
            if (stance.Marks.Count == 0)
            {
                fallback ??= name;
            }
            else if (held is not null && HasMarkOf(held, stance))
            {
                return name;
            }
        }
        return fallback ?? Stances.Keys.First();
    }

    /// <summary>Finds the bone in which the body holds an item with these marks, in the stance that this item gives it, or null.</summary>
    public string? FindHold(IReadOnlyList<DefinitionId> marks) => Stances[FindStance([new HeldThing(default, marks)])].FindHold(marks);

    // Without a query, since a rule can ask in a step.
    private static bool HasMarkOf(IReadOnlyList<HeldThing> held, BodyStance stance)
    {
        for (int thing = 0; thing < held.Count; thing++)
        {
            IReadOnlyList<DefinitionId> marks = held[thing].Marks;
            for (int mark = 0; mark < marks.Count; mark++)
            {
                if (stance.Marks.Contains(marks[mark]))
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Finds the clips of the actions of a body in one of its stances, by the id or a mark of the ability, and under the empty name those for any other. What the stance
    /// lacks is taken from the others.</summary>
    public IReadOnlyDictionary<string, ActionSet> FindActions(BodyStance stance)
    {
        ArgumentNullException.ThrowIfNull(stance);
        Dictionary<string, ActionSet> all = Combine(stance, static one => one.Actions);
        all[""] = new ActionSet { Clips = stance.Attack.Count > 0 ? stance.Attack : Stances.Values.Select(static other => other.Attack).FirstOrDefault(static list => list.Count > 0) ?? [] };
        return all;
    }

    /// <summary>Finds what a stance has by name, and for the names that it lacks what the others have.</summary>
    public Dictionary<string, T> Combine<T>(BodyStance stance, Func<BodyStance, IEnumerable<KeyValuePair<string, T>>> pick)
    {
        ArgumentNullException.ThrowIfNull(pick);
        Dictionary<string, T> all = [];
        foreach ((string name, T value) in Stances.Values.Where(other => other != stance).Append(stance).SelectMany(pick))
        {
            all[name] = value;
        }
        return all;
    }

    /// <summary>Finds a clip of a stance, or if it has none that of the first other stance with one.</summary>
    public string? FindClip(BodyStance stance, Func<BodyStance, string?> pick) => FindClip<string>(stance, pick);

    /// <inheritdoc cref="FindClip(BodyStance, Func{BodyStance, string})"/>
    /// <typeparam name="T">The kind of clip.</typeparam>
    public T? FindClip<T>(BodyStance stance, Func<BodyStance, T?> pick)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(stance);
        ArgumentNullException.ThrowIfNull(pick);
        return pick(stance) ?? Stances.Values.Select(pick).FirstOrDefault(static name => name is not null);
    }

    /// <summary>What is wrong with a body beyond its form, for <c>check</c> of <see cref="ContentCatalog.AddDefinitions"/>.</summary>
    public static IEnumerable<DefinitionFault> Check(BodyDefinition body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (!(body.Height > 0))
        {
            yield return new DefinitionFault("$.height", "A body is higher than 0 metres.");
        }
        foreach (DefinitionFault fault in (body.Gaze?.FindFaults() ?? []).Concat(body.Arms?.FindFaults() ?? []).Concat(body.Strafe?.FindFaults() ?? []))
        {
            yield return fault;
        }
        if (body.Stances.Count == 0)
        {
            yield return new DefinitionFault("$.stances", "A body has at least one stance.");
        }
        if (body.Stances.Count > 0 && body.Stances.Values.All(stance => stance.Marks.Count > 0))
        {
            yield return new DefinitionFault("$.stances", "A body has a stance without marks, for when it holds nothing that has one.");
        }
        foreach ((string name, BodyStance stance) in body.Stances)
        {
            foreach ((string list, ActionClip action) in stance.Attack.Select(static action => ("attack", action))
                .Concat(stance.Actions.SelectMany(static kind => kind.Value.Clips.Select(action => ($"actions.{kind.Key}", action)))))
            {
                if (!(action.HitAt >= 0))
                {
                    yield return new DefinitionFault($"$.stances.{name}.{list}", $"The effect of '{action.Clip}' is at 0 seconds or later.");
                }
            }
            if (stance.Jump?.FindFault() is { } wrong)
            {
                yield return new DefinitionFault($"$.stances.{name}.jump", wrong);
            }
            if (!(stance.Walk.Speed > 0) || (stance.Run is { } run && !(run.Speed > stance.Walk.Speed)))
            {
                yield return new DefinitionFault($"$.stances.{name}", "Walking is faster than 0 and running faster than walking.");
            }
            foreach ((string gait, ClipSpeed? clip) in new[] { ("walk", stance.Walk), ("run", stance.Run), ("sprint", stance.Sprint), ("walkBack", stance.WalkBack), ("walkLeft", stance.WalkLeft), ("walkRight", stance.WalkRight) })
            {
                if (gait.StartsWith("walk", StringComparison.Ordinal) && clip != stance.Walk && !(clip?.Speed is null or > 0))
                {
                    yield return new DefinitionFault($"$.stances.{name}.{gait}.speed", "Walking is faster than 0.");
                }
                float before = -1;
                foreach (float at in clip?.StepsAt ?? [])
                {
                    if (!(at >= 0 && at > before))
                    {
                        yield return new DefinitionFault($"$.stances.{name}.{gait}.stepsAt", $"The steps of '{clip!.Clip}' are at 0 seconds or later, each after the one before.");
                        break;
                    }
                    before = at;
                }
            }
            if (stance.Sprint is not null && stance.Run is null)
            {
                yield return new DefinitionFault($"$.stances.{name}.sprint", "A stance with a sprint has a run too. A single clip that is faster than walking is the run.");
            }
            if (stance.Sprint is { } sprint && stance.Run is { } slower && !(sprint.Speed > slower.Speed))
            {
                yield return new DefinitionFault($"$.stances.{name}.sprint", "A sprint is faster than running.");
            }
        }
    }
}
