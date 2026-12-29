// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Profiling;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <content>Keeps where the bodies are, and finds them by their places.</content>
internal sealed partial class GroundRunner
{
    internal const int BodyLayer = 0;
    internal const int ItemLayer = 1;
    internal const int VolumeLayer = 2;
    internal const int LifelessVolumeLayer = 3;
    internal const int SleeperLayer = 4;
    internal const int SleepingThingLayer = 5;

    // The bodies that exist, are not away and have a place, and in their own layers the items on the ground, the volumes with life and the
    // others that nobody carries. Those who sleep where they are have a layer for the bodies, and one for items and volumes, which only platforms look in.
    // The key is the identifier.
    internal BroadPhase Bodies { get; }

    // The hitboxes that stand apart from their owners, who exist and are not away, with room for each to turn around its owner. They are few and can be far away, so no search among
    // the bodies is widened for them.
    private readonly BroadPhase _apart;

    // Those who stand out from their body by more than MostBeyondOthers, with all of their space. They are in Bodies too. Most worlds never have any, so it is made for the first.
    private BroadPhase? _large;

    // In metres. Up to this all searches look farther for everybody.
    private const float MostBeyondOthers = 0.5f;
    internal List<(float Distance, EntityId Body)> Near { get; } = [];
    private readonly List<(EntityId Owner, TargetShape Box)> _nearBoxes = [];
    private readonly List<ulong> _nearest = [];

    public Request<BodiesPut> AskToPut(IReadOnlyList<BodyPlacement> placements, float? within, EntityId asker)
    {
        ArgumentNullException.ThrowIfNull(placements);
        return placements.Count > 0
            ? _runner.AskFor(_schema.PutBodies, new PutBodies([.. placements]) { Within = within }, asker)
            : throw new ArgumentException("There is no body to put anywhere.", nameof(placements));
    }

    // The request and its outcome keep the copy, so it is not rented.
    public Request<BodiesPut> AskToPut(ReadOnlySpan<BodyPlacement> placements, float? within, EntityId asker) =>
        placements.Length > 0
            ? _runner.AskFor(_schema.PutBodies, new PutBodies(placements.ToArray()) { Within = within }, asker)
            : throw new ArgumentException("There is no body to put anywhere.", nameof(placements));

    public StateKind<NavigationPlace> PlaceKind => _schema.Place;

    public StateKind<CylinderShape> BodyKind => _schema.Body;

    public StateKind<Hitbox> HitboxKind => _schema.Hitbox;

    public StateKind<float> FacingKind => _schema.Facing;

    public void SetPlace(EntityId entity, in NavigationPlace place, float facing)
    {
        if (_runner.Store.TryGet(entity, _schema.Place, out NavigationPlace before) && before.Position != place.Position)
        {
            _runner.MovedFrom.TryAdd(entity, before.Position);
        }
        _runner.Store.Set(entity, _schema.Place, _runner.Platforms.OnDeckOf(entity, place));
        _runner.Store.Set(entity, _schema.Facing, facing);
        UpdateIndex(entity);
    }

    public void PutBodies(IReadOnlyList<BodyPlacement> placements)
    {
        // Whoever is put together with the carrier of a volume stays inside.
        _runner.Volumes.HoldsLeaving = true;
        foreach (BodyPlacement placement in placements)
        {
            bool wasSomewhere = _runner.Store.TryGet(placement.Body, _schema.Place, out NavigationPlace before);
            float facing = _runner.Store.TryGet(placement.Body, _schema.Facing, out float turned) ? turned : 0;
            SetDown(placement.Body, placement.Place, placement.Facing);
            _runner.LetStayWherePut(placement.Body);
            if (wasSomewhere)
            {
                _runner.Falls.Carry(placement.Body, new(before.Position, placement.Place.Position, _runner.Store.Get(placement.Body, _schema.Facing) - facing));
            }
        }
        _runner.Volumes.HoldsLeaving = false;
        _runner.Volumes.LeaveWhereNotPut();
    }

    public void SetDown(EntityId entity, in NavigationPlace place, float? facing)
    {
        float now = _runner.Store.TryGet(entity, _schema.Facing, out float before) ? before : 0;
        SetPlace(entity, place, facing is { } given ? Turning.Normalize(given) : now);
        NoteArrival(entity);
        _runner.NotePut(entity);
    }

    internal StateValue[] StatesOf(in Volume volume) =>
        !BodyBounds.IsFinite(volume.Position) ? throw new ArgumentException($"The position {volume.Position} is not finite.")
            : _schema.VolumeOptions is null ? throw new ArgumentException("No volumes are declared.")
            : [
                _schema.Volume.WithValue(new(volume.Shape, volume.Carrier == default ? volume.Position : default, volume.IsOnGround, volume.IsByBody)),
                .. volume.Carrier == default ? [] : new[] { _schema.CarriedBy.WithTarget(volume.Carrier) },
                .. volume.IsOff ? new[] { _schema.VolumeOff.AsValue() } : [],
            ];

    // Whoever comes to stand somewhere can overlap others there.
    internal void NoteArrival(EntityId entity)
    {
        if (_schema.Movement is not null && _runner.Store.Has(entity, _schema.Place))
        {
            _runner.Store.Clear(entity, _schema.Velocity);
            LetBeParted(entity);
        }
    }

    /// <summary>Parts somebody from those whom they may overlap now. A walk goes on.</summary>
    internal void LetBeParted(EntityId entity)
    {
        if (_schema.Movement is not null)
        {
            _runner.Store.Set(entity, _schema.PushSeconds, PushSeconds);
        }
    }

    /// <summary>Takes up a body after a load. Whoever is in a volume that no longer reaches them leaves in the next step, as without a save.
    /// </summary>
    public void RegisterBody(EntityId body)
    {
        HasHitboxesApart |= IsApart(body, out _);
        _runner.Volumes.IsLoading = true;
        UpdateIndex(body);
        _runner.Volumes.IsLoading = false;
    }

    /// <summary>Lists an entity where it is now, or no longer. It has to be called after each change of its place, and of whether it
    /// exists and is not away.</summary>
    public void UpdateIndex(EntityId entity)
    {
        if (!_runner.Store.TryGet(entity, _schema.Place, out NavigationPlace place))
        {
            if (_runner.Volumes.TryGetBounds(entity, out BoundingBox reach))
            {
                Bodies.Remove(entity.Value);
                bool isAsleep = _runner.IsAway(entity);
                if (_runner.Exists(entity) && (!isAsleep || _runner.StaysInVolumes(entity)))
                {
                    Bodies.Add(entity.Value, reach, isAsleep ? SleepingThingLayer : _runner.Volumes.IsTarget(entity) ? VolumeLayer : LifelessVolumeLayer);
                }
                return;
            }
            _runner.UpdateItemIndex(entity);
            _runner.Platforms.NotePut(entity);
            return;
        }
        bool isAway = _runner.IsAway(entity);
        if (!_runner.Exists(entity) || (isAway && !_runner.Store.Has(entity, _schema.StaysInVolumes)))
        {
            RemoveFromIndex(entity);
            return;
        }
        BoundingBox bounds = GetReached(_runner.Store.Get(entity, _schema.Body), place.Position);
        if (isAway)
        {
            RemoveFromIndex(entity);
            Bodies.Add(entity.Value, bounds, SleeperLayer);
            return;
        }
        Hitbox hitbox = default;
        bool isApart = HasHitboxesApart && IsApart(entity, out hitbox);
        if (isApart)
        {
            ListApart(entity, hitbox, place.Position);
        }
        if (Bodies.Contains(entity.Value))
        {
            Bodies.Move(entity.Value, bounds);
            if (_large?.Contains(entity.Value) == true)
            {
                _large.Move(entity.Value, BoundsOfLarge(entity, place, bounds));
            }
        }
        else
        {
            if (!isApart)
            {
                ListBeyond(entity, place, bounds);
            }
            _runner.NotePut(entity);
            Bodies.Add(entity.Value, bounds, BodyLayer);
        }
    }

    // How far somebody stands out counts for the searches of all, unless it is so much that they are listed on their own.
    private void ListBeyond(EntityId entity, in NavigationPlace place, in BoundingBox bounds)
    {
        CylinderShape body = _runner.Store.Get(entity, _schema.Body);
        float beyond = 0;
        if (_runner.Store.TryGet(entity, _schema.Hitbox, out Hitbox hitbox))
        {
            // At no place in particular, so that everybody of a kind stands out as far.
            BoundingBox own = GetReached(body, Vector3.Zero);
            BoundingBox reached = GetReached(hitbox.Cylinder, Vector3.Zero);
            beyond = Math.Max(hitbox.Radius - body.Radius, Math.Max(reached.Max.Y - own.Max.Y, own.Min.Y - reached.Min.Y));
        }
        MostBeyondBody = Math.Max(MostBeyondBody, beyond);
        float beyondForAreas = Math.Max(beyond, _runner.Store.TryGet(entity, _schema.BoundingRadius, out float given) ? given - Math.Min(body.Radius, body.Height / 2) : 0);
        _mostBeyondBodyForAreas = Math.Max(_mostBeyondBodyForAreas, beyondForAreas);
        if (beyondForAreas > MostBeyondOthers)
        {
            _large ??= new BroadPhase(_runner.SpatialIndexes?.CreateIndex());
            _large.Add(entity.Value, BoundsOfLarge(entity, place, bounds), BodyLayer);
            return;
        }
        BeyondOthers = Math.Max(BeyondOthers, beyond);
        _beyondOthersForAreas = Math.Max(_beyondOthersForAreas, beyondForAreas);
    }

    private BoundingBox BoundsOfLarge(EntityId entity, in NavigationPlace place, BoundingBox bounds)
    {
        BoundingBox reached = GetReached(SpaceOf(entity), place.Position);
        bounds = new(Vector3.Min(bounds.Min, reached.Min), Vector3.Max(bounds.Max, reached.Max));
        if (_runner.Store.TryGet(entity, _schema.BoundingRadius, out float bounding))
        {
            Vector3 middle = _runner.MiddleOf(entity, place);
            bounds = new(Vector3.Min(bounds.Min, middle - new Vector3(bounding)), Vector3.Max(bounds.Max, middle + new Vector3(bounding)));
        }
        return bounds;
    }

    private static BoundingBox GetReached(CylinderShape space, Vector3 place) => ShapeReach.GetBounds(space, place + new Vector3(0, space.Height / 2, 0));

    private void RemoveFromIndex(EntityId body)
    {
        Bodies.Remove(body.Value);
        _large?.Remove(body.Value);
        if (HasHitboxesApart)
        {
            _apart.Remove(body.Value);
            _runner.Hitboxes.Forget(body);
        }
    }

    private void ListApart(EntityId entity, Hitbox hitbox, Vector3 place)
    {
        _runner.Store.TryGet(entity, _schema.BoundingRadius, out float ball);
        bool isListed = _apart.Contains(entity.Value);
        if (!isListed)
        {
            _runner.Hitboxes.Begin(entity, hitbox, ball);
        }
        // A clip changes without anybody being moved in the index, so it has all that the boxes of the clips can touch.
        BoundingBox bounds = _runner.Hitboxes.TryGetReach(entity, out BoundingBox reach) ? new(place + reach.Min, place + reach.Max) : hitbox.GetBounds(place, ball);
        if (isListed)
        {
            _apart.Move(entity.Value, bounds);
        }
        else
        {
            _apart.Add(entity.Value, bounds, BodyLayer);
        }
    }

    /// <summary>Whether anybody has ever had a hitbox that stands apart. While nobody has, nothing is asked about it.</summary>
    public bool HasHitboxesApart { get; private set; }

    private bool IsApart(EntityId entity, out Hitbox hitbox)
    {
        hitbox = default;
        return _runner.Store.TryGet(entity, _schema.Hitbox, out hitbox) && hitbox.IsApart;
    }

    /// <summary>The hitbox that somebody has now, which is that of their clip if their kind has some for the clips.</summary>
    [NoAllocation]
    public Hitbox GetHitboxNow(EntityId entity, in Hitbox own) => own.IsApart ? _runner.Hitboxes.Find(entity, own) : own;

    /// <summary>The hitbox of somebody at a place, if it stands apart from them.</summary>
    [NoAllocation]
    public bool TryGetHitboxApart(EntityId entity, Vector3 place, out TargetShape target)
    {
        bool isApart = IsApart(entity, out Hitbox hitbox);
        target = isApart ? GetHitboxNow(entity, hitbox).At(place, _runner.Store.Get(entity, _schema.Facing)) : default;
        return isApart;
    }

    /// <summary>Adds those whose hitbox stands apart and can be touched on a way.</summary>
    /// <returns>Whether there is any.</returns>
    [NoAllocation]
    public bool AddApart(in BoundingBox bounds, Vector3 displacement, List<EntityId> found)
    {
        if (!HasHitboxesApart)
        {
            return false;
        }
        int before = found.Count;
        foreach (BroadPhaseHit hit in _apart.SweepBox(bounds, displacement, 1u << BodyLayer, BroadPhaseOrder.None).Timed(Queries.FindTouching))
        {
            found.Add(new(hit.Key));
        }
        return found.Count > before;
    }

    /// <summary>Adds those who stand out far from their body and can be touched on a way. They may be listed already.</summary>
    /// <returns>Whether there is any.</returns>
    [NoAllocation]
    public bool AddLarge(in BoundingBox bounds, Vector3 displacement, List<EntityId> found)
    {
        if (_large is null)
        {
            return false;
        }
        int before = found.Count;
        foreach (BroadPhaseHit hit in _large.SweepBox(bounds, displacement, 1u << BodyLayer, BroadPhaseOrder.None).Timed(Queries.FindTouching))
        {
            found.Add(new(hit.Key));
        }
        return found.Count > before;
    }

    /// <summary>How far a hitbox stands out from its body at most, of all who have been here and have it at their place, or 0.</summary>
    public float MostBeyondBody { get; private set; }

    /// <summary>The same without those whom <see cref="AddLarge"/> finds. The index has the bodies, so whoever looks for hitboxes looks farther by this.</summary>
    public float BeyondOthers { get; private set; }

    // The same two for spheres, for which bounding radii count too.
    private float _mostBeyondBodyForAreas;
    private float _beyondOthersForAreas;

    /// <summary>The space in which projectiles and areas reach somebody, if it is another than their body.</summary>
    [NoAllocation]
    public bool TryGetHitbox(EntityId entity, Vector3 place, out TargetShape target)
    {
        bool hasHitbox = _runner.Store.TryGet(entity, _schema.Hitbox, out Hitbox hitbox);
        target = hasHitbox ? GetHitboxNow(entity, hitbox).At(place, _runner.Store.Get(entity, _schema.Facing)) : default;
        return hasHitbox;
    }

    /// <param name="kind">The state.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    /// <param name="isAwake">Whether those away are left out. They cost no sorting then.</param>
    public void FindWith(StateKind kind, List<EntityId> found, bool isAwake = false)
    {
        ThrowIfAsked(kind);
        found.Clear();
        foreach (EntityId entity in _runner.Store.With(kind))
        {
            if (_runner.Exists(entity) && !(isAwake && _runner.IsAway(entity)))
            {
                found.Add(entity);
            }
        }
        found.Sort(static (left, right) => left.Value.CompareTo(right.Value));
    }

    public void FindNear(Vector3 point, float radius, StateKind? having, List<EntityId> found)
    {
        FindNear(point, radius, having, Near);
        ListNearest(found);
    }

    /// <summary>The same with how far each is, in the order of the index, which is none to rely on.</summary>
    [NoAllocation]
    public void FindNear(Vector3 point, float radius, StateKind? having, List<(float Distance, EntityId Body)> found)
    {
        ThrowIfPlacesWereAsked();
        if (having is not null)
        {
            ThrowIfAsked(having);
        }
        found.Clear();
        foreach (BroadPhaseHit hit in Bodies.OverlapSphere(point, radius, 1u << BodyLayer, BroadPhaseOrder.None).Timed(Queries.FindNear))
        {
            EntityId entity = new(hit.Key);
            if (having is not null && !_runner.Store.Has(entity, having))
            {
                continue;
            }
            CylinderShape body = _runner.Store.Get(entity, _schema.Body);
            float distance = BodyBounds.GetDistance(body, _runner.Store.Get(entity, _schema.Place), point);
            if (distance <= radius)
            {
                found.Add((distance, entity));
            }
        }
    }

    [NoAllocation]
    public void FindTouching<TShape>(TShape shape, Vector3 position, List<EntityId> found)
        where TShape : IConvexShape
    {
        ThrowIfPlacesWereAsked();
        Near.Clear();
        foreach (BroadPhaseHit hit in Bodies.SweepBox(
            shape.GetBounds(position), Vector3.Zero, 1u << BodyLayer, BroadPhaseOrder.None).Timed(Queries.FindTouching))
        {
            EntityId entity = new(hit.Key);
            CylinderShape body = _runner.Store.Get(entity, _schema.Body);
            NavigationPlace place = _runner.Store.Get(entity, _schema.Place);
            if (ShapeReach.Touches(shape, position, body, _runner.MiddleOf(entity, place)))
            {
                Near.Add((BodyBounds.GetDistance(body, place, position), entity));
            }
        }
        ListNearest(found);
    }

    [NoAllocation]
    public void FindTargets(Vector3 point, float radius, List<EntityId> found)
    {
        FindBodies(new SphereShape(radius), point, point, _beyondOthersForAreas, countsBall: true);
        foreach (BroadPhaseHit hit in Bodies.OverlapSphere(point, radius, 1u << VolumeLayer, BroadPhaseOrder.None).Timed(Queries.FindTouching))
        {
            _runner.Volumes.TryGetTarget(new(hit.Key), out TargetShape target);
            _nearBoxes.Add((new(hit.Key), target));
        }
        foreach ((EntityId owner, TargetShape target) in _nearBoxes)
        {
            float distance = Vector3.Distance(point, target.GetClosestPoint(point));
            if (distance <= radius + ShapeSweep.Tolerance)
            {
                Near.Add((distance, owner));
            }
        }
        ListNearest(found);
    }

    [NoAllocation]
    public void FindTargets(in BoxShape box, Vector3 position, Vector3 from, List<EntityId> found)
    {
        FindBodies(box, position, from, BeyondOthers, countsBall: false);
        foreach (BroadPhaseHit hit in Bodies.SweepBox(box.GetBounds(position), Vector3.Zero, 1u << VolumeLayer, BroadPhaseOrder.None).Timed(Queries.FindTouching))
        {
            _runner.Volumes.TryGetTarget(new(hit.Key), out TargetShape target);
            _nearBoxes.Add((new(hit.Key), target));
        }
        foreach ((EntityId owner, TargetShape target) in _nearBoxes)
        {
            if (ShapeReach.Touches(box, position, target.Box, target.Middle))
            {
                Near.Add((Vector3.Distance(from, target.GetClosestPoint(from)), owner));
            }
        }
        ListNearest(found);
    }

    /// <summary>How far from the point on which somebody stands an area can reach them at most.</summary>
    [NoAllocation]
    public float GetReachOf(EntityId who)
    {
        if (_runner.Hitboxes.TryGetReach(who, out BoundingBox reach))
        {
            return Vector3.Max(Vector3.Abs(reach.Min), Vector3.Abs(reach.Max)).Length();
        }
        if (IsApart(who, out Hitbox hitbox))
        {
            _runner.Store.TryGet(who, _schema.BoundingRadius, out float ball);
            return (hitbox.Offset ?? default).Turn(Vector3.UnitZ).Length() + hitbox.FullHeight + Math.Max(hitbox.HalfWidth, ball);
        }
        _runner.Store.TryGet(who, _schema.Body, out CylinderShape body);
        return body.Radius + body.Height + _mostBeyondBodyForAreas;
    }

    [NoAllocation]
    public float GetDistanceTo(in Volume volume, EntityId who, Vector3 at)
    {
        bool isApart = TryGetHitboxApart(who, at, out TargetShape apart);
        if (volume.Shape.Kind != VolumeShapeKind.Box && _runner.Store.TryGet(who, _schema.BoundingRadius, out float bounding))
        {
            return Math.Max(0, volume.Shape.GetDistance(volume.Position, isApart ? apart.Middle : _runner.MiddleOf(who, new NavigationPlace(at))) - bounding);
        }
        if (apart.IsBox)
        {
            // Exact for a sphere, and never too near for the others.
            return volume.Shape.GetDistance(volume.Position, apart.GetClosestPoint(volume.Position));
        }
        at = isApart ? apart.Bottom : at;
        CylinderShape body = SpaceOf(who);
        Vector3 nearest = at with { Y = Math.Clamp(volume.Position.Y, at.Y, at.Y + body.Height) };
        return Math.Max(0, volume.Shape.GetDistance(volume.Position, nearest) - body.Radius);
    }

    // With how far each is from a point, and in a list of their own the hitboxes that are boxes and can be touched. A blast reaches the ball around somebody, and a lane goes by the hitbox, as a shot does.
    private void FindBodies<TShape>(TShape shape, Vector3 position, Vector3 from, float beyondBody, bool countsBall)
        where TShape : IConvexShape
    {
        ThrowIfPlacesWereAsked();
        Near.Clear();
        _nearBoxes.Clear();
        BoundingBox bounds = shape.GetBounds(position);
        Vector3 beyond = new(beyondBody);
        foreach (BroadPhaseHit hit in Bodies.SweepBox(
            new(bounds.Min - beyond, bounds.Max + beyond), Vector3.Zero, 1u << BodyLayer, BroadPhaseOrder.None).Timed(Queries.FindTouching))
        {
            EntityId entity = new(hit.Key);
            if ((HasHitboxesApart && IsApart(entity, out _)) || _large?.Contains(hit.Key) == true)
            {
                continue;
            }
            AddStanding(entity);
        }
        if (_large is not null)
        {
            foreach (BroadPhaseHit hit in _large.SweepBox(bounds, Vector3.Zero, 1u << BodyLayer, BroadPhaseOrder.None).Timed(Queries.FindTouching))
            {
                AddStanding(new(hit.Key));
            }
        }
        if (!HasHitboxesApart)
        {
            return;
        }
        foreach (BroadPhaseHit hit in _apart.SweepBox(bounds, Vector3.Zero, 1u << BodyLayer, BroadPhaseOrder.None).Timed(Queries.FindTouching))
        {
            EntityId entity = new(hit.Key);
            TryGetHitboxApart(entity, _runner.Store.Get(entity, _schema.Place).Position, out TargetShape apart);
            if (apart.IsBox && !(countsBall && _runner.Store.Has(entity, _schema.BoundingRadius)))
            {
                _nearBoxes.Add((entity, apart));
                continue;
            }
            AddIfTouched(entity, SpaceOf(entity), new NavigationPlace(apart.Bottom), apart.Middle, shape, position, from, countsBall);
        }

        void AddStanding(EntityId entity)
        {
            NavigationPlace place = _runner.Store.Get(entity, _schema.Place);
            AddIfTouched(entity, SpaceOf(entity), place, countsBall ? _runner.MiddleOf(entity, place) : default, shape, position, from, countsBall);
        }
    }

    // The place is that of the underside of their space, and the ball is around the middle.
    private void AddIfTouched<TShape>(EntityId entity, CylinderShape space, in NavigationPlace place, Vector3 middle, TShape shape, Vector3 position, Vector3 from, bool countsBall)
        where TShape : IConvexShape
    {
        if (countsBall && _runner.Store.TryGet(entity, _schema.BoundingRadius, out float bounding))
        {
            middle -= position;
            if (Vector3.Distance(middle, shape.GetClosestPoint(middle)) < bounding)
            {
                Near.Add((Math.Max(0, Vector3.Distance(middle, from - position) - bounding), entity));
            }
        }
        else if (ShapeReach.Touches(shape, position, space, new TargetShape(space, place.Position).Middle))
        {
            Near.Add((BodyBounds.GetDistance(space, place, from), entity));
        }
    }

    private CylinderShape SpaceOf(EntityId entity) =>
        _runner.Store.TryGet(entity, _schema.Hitbox, out Hitbox hitbox) ? hitbox.Cylinder : _runner.Store.TryGet(entity, _schema.Body, out CylinderShape body) ? body : default;

    private void ThrowIfPlacesWereAsked() => ThrowIfAsked(_schema.Place);

    // For a list that the state of anybody may change.
    internal void ThrowIfAsked(StateKind asked)
    {
        foreach ((EntityId entity, StateKind kind) in _runner.AskedChanges)
        {
            if (kind == asked)
            {
                _runner.ThrowIfAskedToChange(entity, kind);
            }
        }
    }

    internal void ListNearest(List<EntityId> found)
    {
        // As numbers, the distance above the index, since that sorts several times as fast as with a comparison of our own. The bits of floats
        // from 0 on have the order of the floats.
        _nearest.Clear();
        for (int index = 0; index < Near.Count; index++)
        {
            _nearest.Add(((ulong)BitConverter.SingleToUInt32Bits(Near[index].Distance + 0f) << 32) | (uint)index);
        }
        Span<ulong> nearest = CollectionsMarshal.AsSpan(_nearest);
        nearest.Sort();
        found.Clear();
        foreach (ulong one in nearest)
        {
            found.Add(Near[(int)(uint)one].Body);
        }
        Span<EntityId> entities = CollectionsMarshal.AsSpan(found);
        for (int first = 0, end; first < nearest.Length; first = end)
        {
            for (end = first + 1; end < nearest.Length && nearest[end] >> 32 == nearest[first] >> 32; end++)
            {
            }
            if (end - first > 1)
            {
                entities[first..end].Sort(static (left, right) => left.Value.CompareTo(right.Value));
            }
        }
    }

    internal StateValue[] StatesOf(NewEntity entity)
    {
        if (entity.Item is { } item)
        {
            return entity is { Place: null, Body: null, Volume: null, Projectile: null, IsGroup: false } && _schema.ItemOptions is not null
                ? [.. entity.States, .. _runner.StatesOf(item)]
                : throw new ArgumentException("An item has no body and is nothing else, or no items are declared.", nameof(entity));
        }
        if (entity.Body is { Radius: 0 })
        {
            throw new ArgumentException("A body has a radius above 0.", nameof(entity));
        }
        if (entity.Hitbox is { } hitbox && !(entity.Body is { } within && hitbox.Fits(within)))
        {
            throw new ArgumentException("A hitbox is of a body, has a radius above 0 and is at least half as high, or has a height above 0 with an offset, or is a box with each side above 0.", nameof(entity));
        }
        HasHitboxesApart |= entity.Hitbox is { IsApart: true };
        if (entity.BoundingRadius is { } bounding && !(entity.Body is not null && bounding > 0 && float.IsFinite(bounding)))
        {
            throw new ArgumentException("A bounding radius is of a body, and above 0.", nameof(entity));
        }
        if (entity.Projectile is { } projectile)
        {
            return entity is { Place: null, Body: null, Volume: null, IsGroup: false }
                ? [.. entity.States, _schema.Projectile.WithValue(_runner.Projectiles.StateOfNew(projectile)), .. entity is { SplitFrom: null, PassesOver: null } ? (ReadOnlySpan<StateValue>)[] : [_runner.Projectiles.StruckOfNew(entity.SplitFrom, entity.PassesOver)]]
                : throw new ArgumentException("A projectile has no body and is neither a volume nor a group.", nameof(entity));
        }
        if (entity.IsGroup)
        {
            return entity is { Place: null, Body: null, Volume: null } && _schema.GroupOptions is not null
                ? [.. entity.States, _schema.Group.AsValue()]
                : throw new ArgumentException("A group has no body and is no volume, or no groups are declared.", nameof(entity));
        }
        if (entity.Volume is { } volume)
        {
            return entity.Place is null && entity.Body is null
                ? [.. entity.States, .. StatesOf(volume)]
                : throw new ArgumentException("A volume has no body and no place.", nameof(entity));
        }
        if (entity.Place is { } there && !(entity.Body is { } standing && BodyBounds.TryGet(standing, there, out _) && float.IsFinite(entity.Facing)))
        {
            throw new ArgumentException(
                $"{there} or the facing {entity.Facing} is not finite, or there is no body to stand there.", nameof(entity));
        }
        return
        [
            .. entity.States,
            .. (ReadOnlySpan<StateValue>)(entity.Body is { } body ? [_schema.Body.WithValue(body)] : []),
            .. (ReadOnlySpan<StateValue>)(entity.Hitbox is { } struck ? [_schema.Hitbox.WithValue(struck)] : []),
            .. (ReadOnlySpan<StateValue>)(entity.BoundingRadius is { } radius ? [_schema.BoundingRadius.WithValue(radius)] : []),
            .. (ReadOnlySpan<StateValue>)(entity.Place is { } place ? [_schema.Place.WithValue(place), _schema.Facing.WithValue(Turning.Normalize(entity.Facing))] : []),
        ];
    }
}
