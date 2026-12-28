// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Narrative.Scenes.Planning;

/// <summary>Finds steps of a scene that stand where they cannot do their work, by the ways that lead to them.</summary>
internal sealed class SceneFlow(ScenePlan plan)
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<PlannedStep>> _lines = plan.Lines;
    private readonly SceneDefinition _scene = plan.Scene;

    /// <summary>Finds each step that waits for a moment that comes only after it, since every step that says it stands behind it.</summary>
    public IEnumerable<PlannedStep> FindTooEarly()
    {
        List<(string Line, int Index, PlannedStep Step)> steps =
            [.. _lines.SelectMany(static line => line.Value.Select((step, index) => (line.Key, index, step)))];
        Dictionary<string, (string Line, int Index, PlannedStep Step)> starters = [];
        foreach ((string Line, int Index, PlannedStep Step) starter in steps)
        {
            foreach (string line in starter.Step.Lines)
            {
                starters.Add(line, starter);
            }
        }
        return steps.Where(waiting => waiting.Step.EndsAt is { } moment
                && steps.Where(one => one.Step.Kind == StepKind.Moment && one.Step.Number == moment).ToList() is { Count: > 0 } saying
                && saying.TrueForAll(one => IsBehind(one, waiting)))
            .Select(static one => one.Step);

        // A step behind an "all" waits for each of its lines, one behind a "repeat" for its last round, and one behind a "first" for one of its lines.
        bool IsBehind((string Line, int Index, PlannedStep Step) later, (string Line, int Index, PlannedStep Step) earlier)
        {
            for ((string Line, int Index, PlannedStep Step)? at = later; at is { } one; at = Starter(one.Line))
            {
                if (one.Line == earlier.Line)
                {
                    return one.Index > earlier.Index;
                }
            }
            return Starter(earlier.Line) is { Step.Kind: StepKind.All or StepKind.Repeat } outer && IsBehind(later, outer);
        }

        (string Line, int Index, PlannedStep Step)? Starter(string line) => starters.TryGetValue(line, out (string, int, PlannedStep) found) ? found : null;
    }

    /// <summary>Finds the first step of each line to which no way leads, since what stands before it repeats without an end.</summary>
    public IEnumerable<PlannedStep> FindNeverReached() => _lines.Values
        .Select(line => (Line: line, Reached: FindReached(line)))
        .Select(static one => one.Line.Where((step, index) => !one.Reached[index] && step.Kind != StepKind.Jump).FirstOrDefault())
        .OfType<PlannedStep>();

    // Has one more than the line has steps, for its end.
    private bool[] FindReached(IReadOnlyList<PlannedStep> line)
    {
        bool[] reached = new bool[line.Count + 1];
        reached[0] = true;
        for (int index = 0; index < line.Count; index++)
        {
            if (!reached[index])
            {
                continue;
            }
            PlannedStep step = line[index];
            reached[index + 1] |= step.Kind switch
            {
                StepKind.Jump => false,
                StepKind.Repeat => step.Condition is not null,
                StepKind.All => step.Lines.All(HasEnd),
                StepKind.First => step.Lines.Any(HasEnd),
                _ => true,
            };
            if (step.Kind is StepKind.Jump or StepKind.Branch)
            {
                reached[step.Target] = true;
            }
        }
        return reached;

        bool HasEnd(string place) => FindReached(_lines[place])[^1];
    }

    /// <summary>Finds each step that names somebody or something that the same line has taken out of the world in any case.</summary>
    public IEnumerable<(PlannedStep Step, string Name)> FindNamedAfterLeaving() => FindAfter(
        static step => step.Step.When is null ? step.Action?.Command?.Leaving ?? [] : [],
        static step => (step.Action?.Command?.Names ?? []).Concat(step.NamesInView.Concat(new[] { step.Step.Release, step.Step.Hold, step.Step.Attach is null ? null : step.Step.To }.OfType<string>())));

    /// <summary>Finds each step that needs the control or the camera, or gives it back again, and to which every way leads over a step that has given it back.</summary>
    public (IReadOnlyList<PlannedStep> Control, IReadOnlyList<PlannedStep> Camera) FindAfterReturn()
    {
        List<PlannedStep> control = [];
        List<PlannedStep> camera = [];
        Walk(ScenePlan.Main, (false, false));
        return (control, camera);

        // Gives what is back at the end of a line. Steps lead only forward, so all ways to one are known when its turn comes.
        (bool Control, bool Camera) Walk(string place, (bool Control, bool Camera) start)
        {
            IReadOnlyList<PlannedStep> line = _lines[place];
            (bool Control, bool Camera)?[] back = new (bool, bool)?[line.Count + 1];
            back[0] = start;
            for (int index = 0; index < line.Count; index++)
            {
                if (back[index] is not { } now)
                {
                    continue;
                }
                PlannedStep step = line[index];
                bool givesControl = step.Kind == StepKind.Release && step.Step.Release == _scene.TakesControl;
                bool isLeft = _scene.TakesControl is { } role && step.Action?.Command?.Leaving.Contains(role) == true;
                if (now.Control && (givesControl || isLeft || (step.Kind == StepKind.Attach && step.Step.To == ScenePlan.Controlled)))
                {
                    AddOnce(control, step);
                }
                if (now.Camera && (step.IsForCamera || step.Kind == StepKind.CameraReturns))
                {
                    AddOnce(camera, step);
                }
                now = (now.Control || givesControl, now.Camera || step.Kind == StepKind.CameraReturns);
                (bool Control, bool Camera)[] ends = [.. step.Lines.Select(inner => Walk(inner, now))];
                if (step.Kind == StepKind.Repeat && ends[0] != now)
                {
                    // The next round begins with what this one has given back.
                    Walk(step.Lines[0], ends[0]);
                }
                now = step.Kind switch
                {
                    StepKind.All or StepKind.Timeline => (ends.Any(static one => one.Control), ends.Any(static one => one.Camera)),
                    StepKind.First => (ends.All(static one => one.Control), ends.All(static one => one.Camera)),
                    _ => now,
                };
                if (step.Kind != StepKind.Jump)
                {
                    Lead(index + 1, now);
                }
                if (step.Kind is StepKind.Jump or StepKind.Branch)
                {
                    Lead(step.Target, now);
                }
            }
            return back[^1] ?? start;

            static void AddOnce(List<PlannedStep> found, PlannedStep step)
            {
                if (!found.Contains(step))
                {
                    found.Add(step);
                }
            }

            void Lead(int to, (bool Control, bool Camera) with) =>
                back[to] = back[to] is { } other ? (other.Control && with.Control, other.Camera && with.Camera) : with;
        }
    }

    // Finds the steps of a line for somebody to whom an earlier one has done something in any case.
    private IEnumerable<(PlannedStep Step, string Name)> FindAfter(Func<PlannedStep, IReadOnlyList<string>> done, Func<PlannedStep, IEnumerable<string>> named)
    {
        foreach (IReadOnlyList<PlannedStep> line in _lines.Values)
        {
            // To whom every way to a step has done it. Steps lead only forward, so all ways to one are known when its turn comes.
            HashSet<string>?[] gone = new HashSet<string>?[line.Count + 1];
            gone[0] = [];
            for (int index = 0; index < line.Count; index++)
            {
                if (gone[index] is not { } before)
                {
                    continue;
                }
                PlannedStep step = line[index];
                foreach (string name in named(step).Where(before.Contains))
                {
                    yield return (step, name);
                }
                HashSet<string> after = done(step) is { Count: > 0 } now ? [.. before, .. now] : before;
                if (step.Kind != StepKind.Jump)
                {
                    Lead(index + 1, after);
                }
                if (step.Kind is StepKind.Jump or StepKind.Branch)
                {
                    Lead(step.Target, after);
                }
            }

            void Lead(int to, HashSet<string> with) => gone[to] = gone[to] is { } others ? [.. others.Intersect(with)] : with;
        }
    }
}
