// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Closes the ground of the piece on which a box is: the deck of a platform on the way, or the world.</content>
internal sealed partial class GroundWithDecks
{
    // A box that lies still is worked out a little differently in each step.
    private const float SameMeters = 0.01f;
    private const float SameRadians = 0.001f;

    private readonly Dictionary<ulong, BoxOnGround> _boxesOnDecks = [];
    private long _timesClosed;
    private long _timesOpened;

    /// <summary>Finds which ground a box closes on the deck of the platform that carries its owner, or null if the deck has none. A box that lies still stays the same, also after a load.</summary>
    /// <param name="owner">Whose box it is.</param>
    /// <param name="platform">What carries the owner.</param>
    /// <param name="box">In world coordinates.</param>
    public BoxOnGround? FindOnDeck(EntityId owner, EntityId platform, in NavigationObstacle box)
    {
        if (!_runner.Store.Has(platform, _schema.DeckOfPlatform) || !TryGetDeck(platform, out Deck deck))
        {
            return null;
        }
        NavigationObstacle now = new(deck.Frame.ToDeck(box.Center), box.Size, box.YawRadians - deck.Frame.Facing);
        if (_runner.Store.TryGet(owner, _schema.BoxOnDeck, out NavigationObstacle kept) && IsSame(kept, now))
        {
            return new(platform, kept);
        }
        _runner.Store.Set(owner, _schema.BoxOnDeck, now);
        return new(platform, now);
    }

    /// <summary>Closes ground, as <see cref="INavigator.SetObstacle"/> does.</summary>
    /// <returns>Whether it was prepared. That of a deck counts as prepared, since what comes onto it on the way is not known ahead.</returns>
    public bool Close(ulong key, in BoxOnGround ground)
    {
        if (ground.Platform == default)
        {
            return _navigator.SetObstacle(key, ground.Box);
        }
        _boxesOnDecks[key] = ground;
        if (_decks.TryGetValue(ground.Platform, out (ulong Shape, INavigator Ground) deck))
        {
            deck.Ground.SetObstacle(key, ground.Box);
            _timesClosed++;
        }
        return true;
    }

    /// <summary>Opens ground that <see cref="Close"/> has closed with the same key.</summary>
    public void Open(ulong key, in BoxOnGround ground)
    {
        if (ground.Platform == default)
        {
            _navigator.RemoveObstacle(key);
            return;
        }
        _boxesOnDecks.Remove(key);
        if (_decks.TryGetValue(ground.Platform, out (ulong Shape, INavigator Ground) deck))
        {
            deck.Ground.RemoveObstacle(key);
            _timesOpened++;
        }
    }

    // Such as after a load, when the boxes are known before the ground is there.
    private void CloseBoxesOn(EntityId platform, INavigator ground)
    {
        foreach ((ulong key, BoxOnGround box) in _boxesOnDecks)
        {
            if (box.Platform == platform)
            {
                ground.SetObstacle(key, box.Box);
            }
        }
    }

    private static bool IsSame(in NavigationObstacle one, in NavigationObstacle other) =>
        one.Size == other.Size
        && Vector3.Distance(one.Center, other.Center) <= SameMeters
        && MathF.Abs(MathF.IEEERemainder(one.YawRadians - other.YawRadians, MathF.Tau)) <= SameRadians;
}

/// <summary>Ground that a box closes.</summary>
/// <param name="Platform">The platform on the way whose deck it is, or the default for the world.</param>
/// <param name="Box">In the frame of that ground.</param>
internal readonly record struct BoxOnGround(EntityId Platform, NavigationObstacle Box);
