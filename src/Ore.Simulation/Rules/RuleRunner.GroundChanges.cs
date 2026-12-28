// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Lists for the host what has come to the ground and left it. Only items are looked at whose index was brought up to date, which
/// everything does that changes where one lies.</content>
internal sealed partial class RuleRunner
{
    private readonly List<GroundChange> _groundChanges = [];

    // Where items lay at the last list, also those that are away.
    private readonly Dictionary<EntityId, (NavigationPlace Place, float Facing)> _seenOnGround = [];

    // Items that may lie elsewhere since the last list, with who had them or has them, and whether they are new.
    private readonly Dictionary<EntityId, (EntityId Who, bool IsNew)> _groundNews = [];

    public IReadOnlyList<GroundChange> GroundChanges => _groundChanges;

    internal void NoteGround(EntityId item, EntityId who) => _groundNews[item] = _groundNews.GetValueOrDefault(item) with { Who = who };

    /// <summary>After a load nothing has changed.</summary>
    public void LookAtGround()
    {
        _groundNews.Clear();
        foreach (EntityId item in Store.With(_schema.Ground))
        {
            _seenOnGround[item] = (Store.Get(item, _schema.Ground), View.GetFacing(item));
        }
    }

    public void ListGroundChanges()
    {
        _groundChanges.Clear();
        foreach ((EntityId item, (EntityId who, bool isNew)) in _groundNews)
        {
            bool lay = _seenOnGround.TryGetValue(item, out (NavigationPlace, float) before);
            bool lies = Exists(item) && Store.TryGet(item, _schema.Ground, out _);
            (NavigationPlace Place, float Facing) now = lies ? (Store.Get(item, _schema.Ground), View.GetFacing(item)) : default;
            if (lies)
            {
                _seenOnGround[item] = now;
            }
            else
            {
                _seenOnGround.Remove(item);
            }
            if (lies ? !lay || now != before : lay)
            {
                GroundChangeKind kind = lies
                    ? lay ? GroundChangeKind.Moved : isNew ? GroundChangeKind.Created : GroundChangeKind.LaidDown
                    : who != default ? GroundChangeKind.Taken : GroundChangeKind.Removed;
                _groundChanges.Add(new(item, kind, lies ? now.Place : null, now.Facing, kind is GroundChangeKind.LaidDown or GroundChangeKind.Taken ? who : default));
            }
        }
        _groundNews.Clear();
    }
}
