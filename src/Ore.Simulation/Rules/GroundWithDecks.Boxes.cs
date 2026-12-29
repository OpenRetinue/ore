// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Closes the ground of a deck below the boxes that ride on it.</content>
internal sealed partial class GroundWithDecks
{
    // A box that lies still is worked out a little differently in each step.
    private const float SameMeters = 0.01f;
    private const float SameRadians = 0.001f;

    private readonly Dictionary<EntityId, BoxOnDeck> _boxes = [];
    private readonly Dictionary<EntityId, BoxOnDeck> _boxesToClose = [];
    private long _timesClosed;
    private long _timesOpened;

    /// <summary>Notes a box, in world coordinates, that closes the ground of a deck from the next <see cref="ChangeBoxes"/> on. Of several of one owner the first counts.</summary>
    public void NoteBox(EntityId owner, EntityId platform, in NavigationObstacle box)
    {
        if (_boxesToClose.ContainsKey(owner) || !_runner.Store.Has(platform, _schema.DeckOfPlatform) || !TryFindDeck(new(default, KeptPlace.RegionOf(platform)), out Deck deck))
        {
            return;
        }
        NavigationObstacle now = new(deck.Frame.ToDeck(box.Center), box.Size, box.YawRadians - deck.Frame.Facing);
        if (_runner.Store.TryGet(owner, _schema.BoxOnDeck, out NavigationObstacle kept) && IsSame(kept, now))
        {
            now = kept;
        }
        else
        {
            _runner.Store.Set(owner, _schema.BoxOnDeck, now);
        }
        _boxesToClose.Add(owner, new(platform, now));
    }

    /// <summary>Changes the ground of the decks where the boxes noted since the last time differ.</summary>
    public void ChangeBoxes()
    {
        foreach ((EntityId owner, BoxOnDeck before) in _boxes)
        {
            if (!_boxesToClose.TryGetValue(owner, out BoxOnDeck now))
            {
                Open(owner);
            }
            else if (before != now)
            {
                _boxes.Remove(owner);
                OpenGround(owner, before);
            }
        }
        foreach ((EntityId owner, BoxOnDeck now) in _boxesToClose)
        {
            if (_boxes.TryAdd(owner, now))
            {
                Close(owner, now);
            }
        }
        _boxesToClose.Clear();
    }

    /// <summary>Opens the ground of a deck below a box at once.</summary>
    public void Open(EntityId owner)
    {
        if (_boxes.Remove(owner, out BoxOnDeck box))
        {
            _runner.Store.Clear(owner, _schema.BoxOnDeck);
            OpenGround(owner, box);
        }
    }

    /// <summary>As <see cref="ClosedWays.SetOwnGround"/>, on a deck.</summary>
    public void SetOwnGround(EntityId owner, bool closed)
    {
        if (!_boxes.TryGetValue(owner, out BoxOnDeck box))
        {
            return;
        }
        if (closed)
        {
            Close(owner, box);
        }
        else
        {
            OpenGround(owner, box);
        }
    }

    private void OpenGround(EntityId owner, in BoxOnDeck box)
    {
        if (_decks.TryGetValue(box.Platform, out (ulong Shape, INavigator Ground) deck))
        {
            deck.Ground.RemoveObstacle(ClosedWays.KeyOf(owner));
            _timesOpened++;
        }
    }

    private void Close(EntityId owner, in BoxOnDeck box)
    {
        if (_decks.TryGetValue(box.Platform, out (ulong Shape, INavigator Ground) deck))
        {
            deck.Ground.SetObstacle(ClosedWays.KeyOf(owner), box.Box);
            _timesClosed++;
        }
    }

    // Such as after a load, when the boxes are known before the ground is there.
    private void CloseBoxesOn(EntityId platform, INavigator ground)
    {
        foreach ((EntityId owner, BoxOnDeck box) in _boxes)
        {
            if (box.Platform == platform)
            {
                ground.SetObstacle(ClosedWays.KeyOf(owner), box.Box);
            }
        }
    }

    private static bool IsSame(in NavigationObstacle one, in NavigationObstacle other) =>
        one.Size == other.Size
        && Vector3.Distance(one.Center, other.Center) <= SameMeters
        && MathF.Abs(MathF.IEEERemainder(one.YawRadians - other.YawRadians, MathF.Tau)) <= SameRadians;

    private readonly record struct BoxOnDeck(EntityId Platform, NavigationObstacle Box);
}
