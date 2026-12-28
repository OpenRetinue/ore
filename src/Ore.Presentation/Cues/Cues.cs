// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Presentation.Cues;

/// <summary>Chooses what to show for a moment. Each channel has its own cue, the closest one that names the channel, so that a fireball
/// plays the sound of every spell and its own sparks.</summary>
/// <remarks>The closest cue of a channel is the one whose <c>of</c> is closest to what the moment is of, and only if those are equal, the
/// one whose <c>by</c> is closest, and only if those are equal too, the one whose <c>against</c> is. On an axis the distance is the place of
/// the cue's id in the chain of what the moment names: first that kind itself, then the kinds and marks that it has, in the order in which they are written. A cue
/// that does not name the axis is farther than any of them. Cues that are equally close are decided by the order of their ids.</remarks>
public sealed class Cues
{
    // What a cue that does not choose by an axis is away from the moment on it: farther than any mark.
    private const int Unnamed = 127;

    private readonly ICueKinds _kinds;
    private readonly Dictionary<string, List<CueDefinition>> _moments = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<CueDefinition>> _lasting = new(StringComparer.Ordinal);
    private readonly List<DefinitionId> _ofs = [], _bys = [], _againsts = [];

    /// <param name="definitions">The cues, by their ids.</param>
    /// <param name="kinds">What has which marks.</param>
    public Cues(IEnumerable<CueDefinition> definitions, ICueKinds? kinds = null)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        _kinds = kinds ?? NoMarks.Instance;
        foreach (CueDefinition cue in definitions.OrderBy(cue => cue.Id.Value, StringComparer.OrdinalIgnoreCase))
        {
            (string? name, Dictionary<string, List<CueDefinition>> into) = cue.On is { } on ? (on, _moments) : (cue.While, _lasting);
            if (name is null)
            {
                continue;
            }
            if (!into.TryGetValue(name, out List<CueDefinition>? list))
            {
                into[name] = list = [];
            }
            list.Add(cue);
        }
    }

    /// <summary>What holds, such as <c>rule:burning</c>, and the cues for it.</summary>
    public IEnumerable<string> LastingNames => _lasting.Keys;

    /// <summary>Finds the cues for a name that holds, such as <c>rule:burning</c>. Gives false and an empty list if there are none.</summary>
    public bool TryFindLasting(string name, out IReadOnlyList<CueDefinition> cues)
    {
        bool found = _lasting.TryGetValue(name, out List<CueDefinition>? list);
        cues = list ?? [];
        return found;
    }

    /// <summary>Chooses for each of the clip, the sound and the effect the cue that fits the moment closest. A channel that no cue names is null.</summary>
    public CueChoice Choose(in CueMoment moment)
    {
        if (!_moments.TryGetValue(moment.Name, out List<CueDefinition>? candidates))
        {
            return default;
        }
        Chain(moment.Of, _ofs);
        Chain(moment.By, _bys);
        Chain(moment.Against, _againsts);
        (CueChannel? Channel, int Distance) clip = default, sound = default, effect = default;
        foreach (CueDefinition cue in candidates)
        {
            if (!TryMeasure(cue, out int distance))
            {
                continue;
            }
            Take(cue.Clip, distance, ref clip);
            Take(cue.Sound, distance, ref sound);
            Take(cue.Effect, distance, ref effect);
        }
        return new CueChoice(clip.Channel, sound.Channel, effect.Channel);
    }

    private static void Take(CueChannel? named, int distance, ref (CueChannel? Channel, int Distance) best)
    {
        if (named is not null && (best.Channel is null || distance < best.Distance))
        {
            best = (named, distance);
        }
    }

    private void Chain(DefinitionId id, List<DefinitionId> chain)
    {
        chain.Clear();
        if (id != default)
        {
            _kinds.AddChain(id, chain);
        }
    }

    private bool TryMeasure(CueDefinition cue, out int distance)
    {
        distance = 0;
        if (!TryMeasure(cue.Of, _ofs, out int of) || !TryMeasure(cue.By, _bys, out int by) || !TryMeasure(cue.Against, _againsts, out int against))
        {
            return false;
        }
        distance = (((of * 128) + by) * 128) + against;
        return true;
    }

    private static bool TryMeasure(DefinitionId? wanted, List<DefinitionId> chain, out int distance)
    {
        distance = Unnamed;
        if (wanted is not { } id)
        {
            return true;
        }
        int index = chain.IndexOf(id);
        distance = index;
        return index >= 0;
    }
}
