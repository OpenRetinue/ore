// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>Works out what the steps of scenes show that name what they change, and lets go softly what no scene shows any more.</summary>
/// <typeparam name="TStep">A step at work.</typeparam>
/// <typeparam name="TSeen">What is seen now.</typeparam>
internal abstract class FollowedSteps<TStep, TSeen>
    where TStep : struct
    where TSeen : struct
{
    /// <summary>How long what no scene shows any more takes to go.</summary>
    protected const float RestSeconds = 0.5f;

    private readonly List<TStep> _steps = [];
    private readonly List<TSeen> _now = [];
    private readonly List<(TSeen Seen, float Seconds)> _rests = [];

    /// <summary>The steps of all scenes at work in this picture.</summary>
    protected IReadOnlyList<TStep> Found => _steps;

    /// <summary>Finds the steps of all scenes at work. Of those that go on from each other the last is what counts now.</summary>
    protected abstract void Find(WorldView world, float fraction, List<TStep> found);

    /// <summary>Whether two steps are about the same.</summary>
    protected abstract bool AreSame(in TStep one, in TStep other);

    /// <summary>Whether two are the same, at different times.</summary>
    protected abstract bool AreSame(in TSeen one, in TSeen other);

    /// <summary>In which tick it began, and how long it takes.</summary>
    protected abstract (long Since, float Seconds) TimesOf(in TStep step);

    /// <summary>Finds what is seen at a share of the time of a step, from what was seen when it began. It is null for nothing.</summary>
    protected abstract TSeen? Go(WorldView world, in TSeen? from, in TStep step, float share);

    /// <summary>Whether it still has to go once no scene shows it.</summary>
    protected abstract bool HasRest(in TSeen seen);

    /// <summary>What is left of it at a share of the time in which it goes.</summary>
    protected abstract TSeen Rest(in TSeen seen, float share);

    public void Clear()
    {
        _now.Clear();
        _rests.Clear();
    }

    public void Follow(WorldView world, List<TSeen> found, float seconds, float fraction)
    {
        Find(world, fraction, _steps);
        found.Clear();
        for (int index = 0; index < _steps.Count; index++)
        {
            if (FindSame(index, -1) < 0 && FindNow(world, index, fraction) is { } seen)
            {
                found.Add(seen);
            }
        }
        FollowRests(found, seconds);
        _now.Clear();
        _now.AddRange(found);
        foreach ((TSeen seen, float since) in _rests)
        {
            found.Add(Rest(seen, since / RestSeconds));
        }
    }

    // Goes from the first step that still counts to the last. One before the last is where it was when the next began.
    private TSeen? FindNow(WorldView world, int first, float fraction)
    {
        TSeen? seen = null;
        for (int index = first; index >= 0;)
        {
            int next = FindSame(index, 1);
            (long since, float seconds) = TimesOf(_steps[index]);
            float elapsed = next < 0 ? ScenesView.SecondsSince(world, since, fraction) : (float)(TimesOf(_steps[next]).Since - since) / world.TicksPerSecond;
            seen = Go(world, seen, _steps[index], elapsed >= seconds ? 1 : elapsed / seconds);
            index = next;
        }
        return seen;
    }

    // The next step before or after one that is about the same, or -1.
    private int FindSame(int of, int way)
    {
        for (int index = of + way; index >= 0 && index < _steps.Count; index += way)
        {
            if (AreSame(_steps[index], _steps[of]))
            {
                return index;
            }
        }
        return -1;
    }

    private void FollowRests(List<TSeen> found, float seconds)
    {
        foreach (ref (TSeen Seen, float Seconds) rest in CollectionsMarshal.AsSpan(_rests))
        {
            rest.Seconds += seconds;
        }
        foreach (TSeen seen in _now)
        {
            if (HasRest(seen) && !Has(found, seen))
            {
                _rests.Add((seen, seconds));
            }
        }
        for (int index = _rests.Count - 1; index >= 0; index--)
        {
            if (_rests[index].Seconds >= RestSeconds || Has(found, _rests[index].Seen))
            {
                _rests.RemoveAt(index);
            }
        }
    }

    private bool Has(List<TSeen> among, in TSeen seen)
    {
        foreach (TSeen one in among)
        {
            if (AreSame(one, seen))
            {
                return true;
            }
        }
        return false;
    }
}
