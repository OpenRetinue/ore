// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Presentation.Debugging;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Cues;

/// <summary>Tells what holds for somebody, as names such as <c>rule:burning</c>. A game adds its own.</summary>
public interface ICueSource
{
    /// <summary>Adds the name of everything that holds for <paramref name="who"/> now.</summary>
    void Collect(WorldView view, EntityId who, List<string> names);

    /// <summary>What changes of somebody whenever the source may tell something else of them, such as <see cref="ChangeAspects.Rules"/> of <see cref="WorldView.ChangeAspects"/>.
    /// It is then asked of them again only after such a change. By default null, for a source that is asked after each step.</summary>
    ChangeAspect? GetAspect(WorldView view) => null;
}

/// <summary>The host, told what begins and what ends.</summary>
public interface ILastingListener
{
    /// <summary>Called when the cue begins to be shown for somebody.</summary>
    void Began(EntityId who, CueDefinition cue);

    /// <summary>Called when the cue ends for somebody, also when they are no longer shown.</summary>
    void Ended(EntityId who, CueDefinition cue);
}

/// <summary>Compares what should be shown with what is shown, after each step, so that what lasts cannot stay behind: a state that
/// began and ended in one step was never shown, whoever is no longer shown is ended, and after a save is loaded what holds begins again.
/// </summary>
public sealed class LastingCues
{
    private readonly Dictionary<string, (CueDefinition Cue, int Index)[]> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<(EntityId Who, int Cue), (CueDefinition Cue, long Round)> _shown = [];
    private readonly List<(EntityId Who, int Cue)> _ended = [];
    private readonly List<string> _names = [];
    private readonly Dictionary<EntityId, Followed> _followed = [];
    private readonly Stack<Followed> _unused = [];
    private readonly ICueSource[] _sources;
    private readonly ILastingListener _listener;
    private readonly FaultLog? _faults;
    private long _round;

    /// <summary>Follows the lasting names of the cues, asked of the sources, and tells the listener what begins and what ends.</summary>
    /// <param name="cues">The cues of the game.</param>
    /// <param name="sources">Tell what holds for somebody.</param>
    /// <param name="listener">Shows it.</param>
    /// <param name="faults">Gets the exception of a source, which then counts as telling nothing of the one it was asked about, and all else goes on. Without it the exception is thrown.</param>
    public LastingCues(Cues cues, IReadOnlyList<ICueSource> sources, ILastingListener listener, FaultLog? faults = null)
    {
        ArgumentNullException.ThrowIfNull(cues);
        (_sources, _listener, _faults) = ([.. sources], listener, faults);
        int index = 0;
        foreach (string name in cues.LastingNames)
        {
            cues.TryFindLasting(name, out IReadOnlyList<CueDefinition> found);
            _byName[name] = [.. found.Select(cue => (cue, index++))];
        }
    }

    /// <summary>How many cues are shown now, in all.</summary>
    public int Count => _shown.Count;

    /// <param name="view">The world after the step.</param>
    /// <param name="shown">Whoever is shown. What is shown for anybody else ends.</param>
    public void Update(WorldView view, IReadOnlyList<EntityId> shown)
    {
        _round++;
        for (int shownIndex = 0; shownIndex < shown.Count; shownIndex++)
        {
            EntityId who = shown[shownIndex];
            if (!_followed.TryGetValue(who, out Followed? followed))
            {
                _followed[who] = followed = _unused.TryPop(out Followed? unused) ? unused : new Followed(_sources.Length);
            }
            followed.Round = _round;
            for (int source = 0; source < _sources.Length; source++)
            {
                Answer answer = followed.Answers[source];
                Ask(view, who, _sources[source], answer);
                foreach ((CueDefinition cue, int index) in answer.Cues)
                {
                    ref (CueDefinition Cue, long Round) entry = ref CollectionsMarshal.GetValueRefOrAddDefault(_shown, (who, index), out bool exists);
                    entry = (cue, _round);
                    if (!exists)
                    {
                        _listener.Began(who, cue);
                    }
                }
            }
        }
        End(_round);
        if (_followed.Count > shown.Count)
        {
            Forget(_round);
        }
    }

    /// <summary>Ends everything that is shown, such as when another world is shown. What holds there begins at the next
    /// <see cref="Update"/>.</summary>
    public void Reset()
    {
        End(-1);
        Forget(-1);
    }

    /// <summary>Ends what is shown for one, such as when they are shown by another node than before. What holds for them begins anew at the next <see cref="Update"/>.</summary>
    public void End(EntityId who)
    {
        _ended.Clear();
        foreach ((EntityId Who, int Cue) key in _shown.Keys)
        {
            if (key.Who == who)
            {
                _ended.Add(key);
            }
        }
        TellEnded();
    }

    // Leaves the answer as it is if nothing has changed that it depends on.
    private void Ask(WorldView view, EntityId who, ICueSource source, Answer answer)
    {
        try
        {
            uint? revision = source.GetAspect(view) is { } aspect ? view.GetRevision(who, aspect) : null;
            if (revision is not null && revision == answer.Revision)
            {
                return;
            }
            answer.Clear();
            _names.Clear();
            source.Collect(view, who, _names);
            foreach (string name in _names)
            {
                if (_byName.TryGetValue(name, out (CueDefinition Cue, int Index)[]? entries))
                {
                    answer.Cues.AddRange(entries);
                }
            }
            answer.Revision = revision;
        }
        catch (Exception error) when (_faults is not null)
        {
            answer.Clear();
            _faults.Write(who, source, error);
        }
    }

    private void Forget(long keep)
    {
        foreach ((EntityId who, Followed followed) in _followed)
        {
            if (followed.Round != keep)
            {
                _followed.Remove(who);
                foreach (Answer answer in followed.Answers)
                {
                    answer.Clear();
                }
                _unused.Push(followed);
            }
        }
    }

    private void End(long keep)
    {
        _ended.Clear();
        foreach (((EntityId who, int cue), (CueDefinition _, long round)) in _shown)
        {
            if (round != keep)
            {
                _ended.Add((who, cue));
            }
        }
        TellEnded();
    }

    private void TellEnded()
    {
        foreach ((EntityId who, int cue) in _ended)
        {
            CueDefinition definition = _shown[(who, cue)].Cue;
            _shown.Remove((who, cue));
            _listener.Ended(who, definition);
        }
    }

    /// <summary>Somebody who is shown, with the last answer of each source.</summary>
    private sealed class Followed(int sources)
    {
        public Answer[] Answers { get; } = [.. Enumerable.Range(0, sources).Select(static _ => new Answer())];

        public long Round { get; set; }
    }

    /// <summary>The cues for what a source told of somebody, and the number of its aspect then, or null if it has to be asked again.</summary>
    private sealed class Answer
    {
        public List<(CueDefinition Cue, int Index)> Cues { get; } = [];

        public uint? Revision { get; set; }

        public void Clear()
        {
            Cues.Clear();
            Revision = null;
        }
    }
}
