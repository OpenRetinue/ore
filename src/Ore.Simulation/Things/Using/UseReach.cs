// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Things.Using;

/// <summary>From where somebody can use a thing.</summary>
internal sealed class UseReach
{
    // In metres.
    private const float AtStand = 0.3f;
    private const float MostHeight = 2;

    // The edge of the thing is solid itself.
    private const float BeforeEdge = 0.05f;

    private readonly WorldView _world;
    private readonly EntityId _user;
    private readonly CylinderShape _body;
    private readonly Usable _usable;
    private readonly BoxShape _box;

    private UseReach(WorldView world, EntityId user, Usable usable, BoxShape box, Vector3 middle)
    {
        (_world, _user, _usable, _box, Middle) = (world, user, usable, box, middle);
        world.TryGetBody(user, out _body);
    }

    public Vector3 Middle { get; }

    /// <summary>It is null for a thing that has no place.</summary>
    public static UseReach? Find(WorldView world, EntityId user, EntityId thing)
    {
        if (Usables.FindForUse(world, thing) is not { } usable)
        {
            return null;
        }
        if (world.IsVolume(thing))
        {
            Volume volume = world.GetVolume(thing);
            return new(world, user, usable, volume.Shape.BoxAround, volume.Position);
        }
        if (!world.TryGetBody(thing, out CylinderShape body) || !world.TryGetPlace(thing, out NavigationPlace place))
        {
            return null;
        }
        Vector3 size = new(body.Radius * 2, body.Height, body.Radius * 2);
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, world.GetFacing(thing));
        return new(world, user, usable, new BoxShape(size, turn), place.Position + new Vector3(0, body.Height / 2, 0));
    }

    public bool Contains(Vector3 place)
    {
        if (_usable.Stands.Count > 0)
        {
            return _usable.Stands.Any(stand => AlongGround(PlaceOf(stand) - place) <= AtStand && IsNearInHeight(place));
        }
        Vector3 eyes = place + new Vector3(0, _body.Height * 0.9f, 0);
        Vector3 edge = Middle + _box.GetClosestPoint(eyes - Middle);
        Vector3 way = edge - eyes;
        float length = way.Length();
        return AlongGround(way) - _body.Radius <= _usable.Reach
            && IsNearInHeight(place)
            && (length <= BeforeEdge || _world.IsClear(eyes, eyes + (way * (1 - (BeforeEdge / length))), SolidFor.Shots));
    }

    /// <summary>Places that the user can get to and from which the thing is in reach.</summary>
    public IReadOnlyList<NavigationPlace> FindGoals()
    {
        Vector3 bottom = Middle - new Vector3(0, _box.Size.Y / 2, 0);
        IEnumerable<Vector3> wanted = _usable.Stands.Count > 0 ? _usable.Stands.Select(PlaceOf) : PlacesAlongEdge.Around(_box, bottom, _body.Radius + (_usable.Reach / 2));
        return PlacesAlongEdge.Find(_world, _user, _box, bottom, wanted, Contains);
    }

    /// <summary>Where the party of the user gathers.</summary>
    public IReadOnlyList<Vector3> FindGatheringPlaces() => [.. _usable.GathersAt.Select(PlaceOf)];

    private Vector3 PlaceOf(Vector3 stand) => PlaceOf(stand, _box, Middle);

    /// <summary>Where a place is that is counted from the middle of the underside of a box and turns with it.</summary>
    public static Vector3 PlaceOf(Vector3 place, in BoxShape box, Vector3 middle) => middle - new Vector3(0, box.Size.Y / 2, 0) + Vector3.Transform(place, box.Orientation);

    private bool IsNearInHeight(Vector3 place) => Math.Abs(place.Y - Middle.Y) <= (_box.Size.Y / 2) + MostHeight;

    private static float AlongGround(Vector3 way) => new Vector2(way.X, way.Z).Length();
}
