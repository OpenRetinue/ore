// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>
/// The links of one kind, which can be followed both ways. The sources of a target can change while they are listed: a
/// pass covers the links that were there when it began and skips those cleared since. A source that was linked again
/// counts as new, and is not visited.
/// </summary>
internal sealed class LinkStore(LinkKind kind) : IStateStore
{
    private const string SavedName = "links";

    private readonly StateSet<Link> _links = new();
    private readonly StateSet<LinkChain> _chains = new();
    private readonly PassBuffers<(EntityId Source, ulong Serial)> _passLinks = new();
    private ulong _lastSerial;

    public EntitySet Entities => _links;

    public EntitySet Targets => _chains;

    public LinkKind Kind => kind;

    public int CountSources(EntityId target) => _chains.TryGet(target, out LinkChain chain) ? chain.Count : 0;

    public bool TryGetTarget(EntityId source, out EntityId target)
    {
        bool found = _links.TryGet(source, out Link link);
        target = link.Target;
        return found;
    }

    /// <summary>Finds any source of a target, and returns false when it has none.</summary>
    public bool TryGetSource(EntityId target, out EntityId source)
    {
        bool found = _chains.TryGet(target, out LinkChain chain);
        source = chain.First;
        return found;
    }

    /// <summary>Whether a link would lead back to its source, for a kind that refuses that.</summary>
    public bool WouldLoop(EntityId source, EntityId target)
    {
        if (!kind.RefusesLoops)
        {
            return false;
        }
        EntityId current = target;
        do
        {
            if (current == source)
            {
                return true;
            }
        }
        while (TryGetTarget(current, out current));
        return false;
    }

    /// <summary>Links a source to a target, in place of the target it had.</summary>
    public void Set(EntityId source, EntityId target)
    {
        if (_links.TryGet(source, out Link old))
        {
            if (old.Target == target)
            {
                return;
            }
            Detach(old);
        }
        _chains.TryGet(target, out LinkChain chain);
        if (chain.Count > 0)
        {
            SetPrevious(chain.First, source);
        }
        _links.Set(source, new Link(target, Previous: default, Next: chain.First, ++_lastSerial));
        _chains.Set(target, new LinkChain(source, chain.Count + 1));
    }

    /// <summary>Clears the link of a source, and returns false when it has none.</summary>
    public bool Remove(EntityId entity)
    {
        if (!_links.TryGet(entity, out Link link))
        {
            return false;
        }
        Detach(link);
        return _links.Remove(entity);
    }

    public bool AreAlike(EntityId one, EntityId other) =>
        TryGetTarget(one, out EntityId target) == TryGetTarget(other, out EntityId others) && target == others;

    public void Repeat(EntityId from, EntityId to)
    {
        TryGetTarget(from, out EntityId target);
        Set(to, target);
    }

    public IStateCopy CreateCopy() => new Copy();

    public void CopyTo(IStateCopy copy, ReadOnlySpan<EntityId> entities)
    {
        foreach (EntityId entity in entities)
        {
            if (_links.TryGet(entity, out Link link))
            {
                ((Copy)copy).Links.Add((entity, link.Target, link.Serial));
            }
        }
    }

    public void Read(StateReader reader)
    {
        foreach (JsonElement row in reader.Rows(SavedName))
        {
            EntityId source = reader.ReadNewOwner(row[0], _links);
            EntityId target = reader.ReadTarget(row[1]);
            if (WouldLoop(source, target))
            {
                throw new InvalidDataException($"The link from {source} to {target} leads back to {source}.");
            }
            Set(source, target);
        }
    }

    /// <summary>Begins a pass over the sources of a target.</summary>
    public Pass BeginPass(EntityId target) => new(this, target);

    // Takes a link out of the chain of its target.
    private void Detach(Link link)
    {
        _chains.TryGet(link.Target, out LinkChain chain);
        if (chain.Count == 1)
        {
            _chains.Remove(link.Target);
            return;
        }
        if (link.Next != default)
        {
            SetPrevious(link.Next, link.Previous);
        }
        if (link.Previous != default)
        {
            SetNext(link.Previous, link.Next);
        }
        EntityId first = link.Previous == default ? link.Next : chain.First;
        _chains.Set(link.Target, new LinkChain(first, chain.Count - 1));
    }

    private void SetPrevious(EntityId source, EntityId previous)
    {
        _links.TryGet(source, out Link link);
        _links.Set(source, link with { Previous = previous });
    }

    private void SetNext(EntityId source, EntityId next)
    {
        _links.TryGet(source, out Link link);
        _links.Set(source, link with { Next = next });
    }

    /// <summary>One listing of the sources of a target. It has to be disposed, as <c>foreach</c> does.</summary>
    public ref struct Pass
    {
        private readonly LinkStore _store;
        private readonly (EntityId Source, ulong Serial)[] _planned;
        private readonly int _count;
        private int _next;

        internal Pass(LinkStore store, EntityId target)
        {
            _store = store;
            store._chains.TryGet(target, out LinkChain chain);
            _planned = store._passLinks.Rent(chain.Count);
            EntityId source = chain.First;
            while (store._links.TryGet(source, out Link link))
            {
                _planned[_count++] = (source, link.Serial);
                source = link.Next;
            }
        }

        public EntityId Current { get; private set; }

        public bool MoveNext()
        {
            while (_next < _count)
            {
                (EntityId source, ulong serial) = _planned[_next++];
                if (_store._links.TryGet(source, out Link link) && link.Serial == serial)
                {
                    Current = source;
                    return true;
                }
            }
            return false;
        }

        public readonly void Dispose() => _store._passLinks.Return(_planned);
    }

    private sealed class Copy : IStateCopy
    {
        public List<(EntityId Source, EntityId Target, ulong Serial)> Links { get; } = [];

        public void Clear() => Links.Clear();

        public void Write(Utf8JsonWriter writer)
        {
            // In the order in which they were linked, since that of the sources of a target follows from it when they are read.
            Links.Sort(static (left, right) => left.Serial.CompareTo(right.Serial));
            writer.WriteStartArray(SavedName);
            foreach ((EntityId source, EntityId target, _) in Links)
            {
                writer.WriteStartArray();
                writer.WriteNumberValue(source.Value);
                writer.WriteNumberValue(target.Value);
                writer.WriteEndArray();
            }
            writer.WriteEndArray();
        }
    }
}
