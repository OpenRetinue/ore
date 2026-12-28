// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes.Planning;

/// <summary>Where somebody is once all steps of a scene are done.</summary>
/// <param name="Who">Their role, or those of all who go together.</param>
/// <param name="Goal">Where their last movement leads: somebody, a thing, a point or a place that is found from others.</param>
/// <param name="Step">The step that moves them.</param>
/// <param name="Kept">The number of the kept place that it is, or null.</param>
/// <param name="Places">The numbers under which the scene keeps the place of each of them once they walk together, or null.</param>
/// <param name="Second">When that movement comes in the timeline that is laid out now.</param>
internal sealed record LastMovement(IReadOnlyList<string> Who, WrittenPlace Goal, SceneStep Step, int? Kept, IReadOnlyList<int>? Places = null, float Second = 0)
{
    /// <summary>What puts them all there.</summary>
    public PlannedAction? Put { get; init; }
}

/// <summary>The movements of a scene in the order in which they come, as far as it is certain that they are done.</summary>
internal sealed class LastMovements
{
    private readonly List<LastMovement> _all = [];
    private readonly HashSet<string> _movedInTimelines = [];
    private int _uncertain;

    public int Count => _all.Count;

    /// <summary>Notes what a step does, unless a condition, a chance or a moment decides about it.</summary>
    /// <param name="step">The step.</param>
    /// <param name="movement">Whom its command moves, or null for nobody.</param>
    /// <param name="goal">Where to, or null if that cannot be read.</param>
    /// <param name="kept">The number of the kept place to which it leads, or null.</param>
    /// <param name="places">As <see cref="LastMovement.Places"/>.</param>
    /// <param name="isInTimeline">Whether it is in a timeline.</param>
    public void Add(SceneStep step, CommandMovement? movement, WrittenPlace? goal, int? kept, IReadOnlyList<int>? places, bool isInTimeline)
    {
        if (_uncertain > 0 || movement is null || step.UntilMoment is not null || step.GetWho(movement.Who) is not { Count: > 0 } who
            || goal is null)
        {
            return;
        }
        _all.Add(new(who, goal, step, kept, places));
        if (isInTimeline)
        {
            _movedInTimelines.UnionWith(who);
        }
    }

    /// <summary>What is added from here to <see cref="EndUncertain"/> may not be done.</summary>
    public void BeginUncertain() => _uncertain++;

    public void EndUncertain() => _uncertain--;

    /// <summary>Says when an entry comes whose movements were added last.</summary>
    /// <param name="from">How many there were before.</param>
    /// <param name="second">The second of the entry.</param>
    public void Delay(int from, float second)
    {
        for (int index = from; index < _all.Count; index++)
        {
            _all[index] = _all[index] with { Second = _all[index].Second + second };
        }
    }

    /// <summary>Puts the movements of a timeline in the order of their seconds.</summary>
    /// <param name="from">How many there were before it.</param>
    public void Sort(int from)
    {
        LastMovement[] sorted = [.. _all.Skip(from).OrderBy(static one => one.Second)];
        _all.RemoveRange(from, _all.Count - from);
        _all.AddRange(sorted.Select(static one => one with { Second = 0 }));
    }

    /// <summary>The last movement of each whom a timeline moves. Whoever goes to one of the others comes after that one, and before those who go together comes what each of them did before, since they keep
    /// their places to each other.</summary>
    public IReadOnlyList<LastMovement> Find()
    {
        SortedSet<int> last = [.. _movedInTimelines.Select(who => FindBefore(who, _all.Count))];
        for (Stack<int> together = new(last); together.TryPop(out int index);)
        {
            foreach (int before in _all[index].Who.Count == 1 ? [] : _all[index].Who.Select(who => FindBefore(who, index)).Where(static before => before >= 0))
            {
                if (last.Add(before))
                {
                    together.Push(before);
                }
            }
        }
        List<int> open = [.. last];
        List<LastMovement> found = [];
        while (open.Count > 0)
        {
            int next = open.FindIndex(CanCome) is >= 0 and var free ? open[free] : open[0];
            open.Remove(next);
            found.Add(_all[next]);
        }
        return found;

        bool CanCome(int index) =>
            !_all[index].Goal.Names.Any(name => !_all[index].Who.Contains(name) && open.Exists(other => _all[other].Who.Contains(name)))
            && !open.Exists(other => other < index && _all[other].Who.Intersect(_all[index].Who).Any());

        int FindBefore(string who, int end) => _all.GetRange(0, end).FindLastIndex(one => one.Who.Contains(who));
    }
}
