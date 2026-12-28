// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Presentation.Selecting;

/// <summary>Whom a player has selected, in that order, and the one of them that has the focus: whom the camera follows and who does what
/// only one can do, such as to talk. Every change tells whether there was one.</summary>
public sealed class Selection
{
    private readonly List<EntityId> _members = [];

    /// <summary>Who is selected, in the order in which they were selected.</summary>
    public IReadOnlyList<EntityId> Members => _members;

    /// <summary>One of <see cref="Members"/>, or the default if there are none.</summary>
    public EntityId Focus { get; private set; }

    /// <summary>Selects one alone.</summary>
    public bool Select(EntityId entity) => Select([entity]);

    /// <summary>Selects these alone. The focus stays if it is one of them, and is otherwise the first.</summary>
    public bool Select(ReadOnlySpan<EntityId> entities)
    {
        if (entities.SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_members)))
        {
            return false;
        }
        _members.Clear();
        foreach (EntityId entity in entities)
        {
            if (!_members.Contains(entity))
            {
                _members.Add(entity);
            }
        }
        if (!_members.Contains(Focus))
        {
            Focus = _members.Count > 0 ? _members[0] : default;
        }
        return true;
    }

    /// <summary>Selects one more, which gets the focus.</summary>
    public bool Add(EntityId entity)
    {
        bool isNew = !_members.Contains(entity);
        if (isNew)
        {
            _members.Add(entity);
        }
        return SetFocus(entity) || isNew;
    }

    /// <summary>Selects these too. The focus stays where it is, if there is one.</summary>
    public bool Add(ReadOnlySpan<EntityId> entities)
    {
        int before = _members.Count;
        foreach (EntityId entity in entities)
        {
            if (!_members.Contains(entity))
            {
                _members.Add(entity);
            }
        }
        if (before == 0 && _members.Count > 0)
        {
            Focus = _members[0];
        }
        return _members.Count > before;
    }

    /// <summary>Takes one out that is selected, or else adds it.</summary>
    public bool Toggle(EntityId entity) => Remove(entity) || Add(entity);

    /// <summary>Takes one out. If it had the focus, the one after it gets that.</summary>
    public bool Remove(EntityId entity)
    {
        int index = _members.IndexOf(entity);
        if (index < 0)
        {
            return false;
        }
        _members.RemoveAt(index);
        if (Focus == entity)
        {
            Focus = _members.Count > 0 ? _members[index % _members.Count] : default;
        }
        return true;
    }

    /// <summary>Takes out all who may not stay, such as those who are gone.</summary>
    public bool RemoveWhere(Predicate<EntityId> isToGo)
    {
        ArgumentNullException.ThrowIfNull(isToGo);
        bool hasChanged = false;
        for (int index = _members.Count - 1; index >= 0; index--)
        {
            hasChanged |= isToGo(_members[index]) && Remove(_members[index]);
        }
        return hasChanged;
    }

    /// <summary>Gives the focus to one who is selected.</summary>
    /// <returns>False also if it is not selected.</returns>
    public bool SetFocus(EntityId entity)
    {
        if (Focus == entity || !_members.Contains(entity))
        {
            return false;
        }
        Focus = entity;
        return true;
    }

    /// <summary>Goes on to the next. While several are selected, that is the focus among them, and the selection stays. Otherwise the next
    /// one of the party is selected alone, so one key does both.</summary>
    /// <param name="party">All who can be selected, in the order in which the player sees them.</param>
    /// <param name="isForward">Whether it goes on and not back.</param>
    /// <param name="maySelect">Tells who can be selected now. Null for all.</param>
    public bool SelectNext(ReadOnlySpan<EntityId> party, bool isForward = true, Predicate<EntityId>? maySelect = null)
    {
        int step = isForward ? 1 : -1;
        if (_members.Count > 1)
        {
            return SetFocus(_members[Wrap(_members.IndexOf(Focus) + step, _members.Count)]);
        }
        int at = party.IndexOf(Focus);
        // From nobody, the next is the first and the one before is the last.
        at = at < 0 && !isForward ? 0 : at;
        for (int count = 1; count <= party.Length; count++)
        {
            EntityId entity = party[Wrap(at + (step * count), party.Length)];
            if (maySelect?.Invoke(entity) ?? true)
            {
                return Select(entity);
            }
        }
        return false;
    }

    private static int Wrap(int index, int count) => ((index % count) + count) % count;
}
