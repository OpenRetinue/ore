// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Ragdolls;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Reads where bodies are, what can be hit of them and how they lie.</content>
public sealed partial class WorldView
{
    /// <summary>The space that an entity takes up where it stands, if it has a body.</summary>
    public bool TryGetBody(EntityId entity, out CylinderShape body) => TryGet(entity, _runner.OnGround.BodyKind, out body);

    /// <summary>The space in which somebody can be seen, reached and struck, if they are anywhere.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change their place in this call.</exception>
    public bool TryGetTarget(EntityId who, out TargetShape target)
    {
        if (!TryGetPlace(who, out NavigationPlace place))
        {
            return _runner.Volumes.TryGetTarget(who, out target);
        }
        TryGetBody(who, out CylinderShape body);
        target = new(body, place.Position);
        return true;
    }

    /// <summary>The space in which projectiles and areas reach somebody, if it is another than their body, see <see cref="NewEntity.Hitbox"/>.</summary>
    /// <returns>Whether they have one. The space of all others is that of <see cref="TryGetTarget(EntityId, out TargetShape)"/>.</returns>
    /// <exception cref="InvalidOperationException">The rule has asked to change their place in this call.</exception>
    public bool TryGetHitbox(EntityId who, out TargetShape target)
    {
        target = default;
        return TryGetPlace(who, out NavigationPlace place) && _runner.OnGround.TryGetHitbox(who, place.Position, out target);
    }

    /// <summary>The hitbox of somebody without their place, such as for a host that draws them elsewhere than they are. It is the one that they were given, or that of the clip that they play, see
    /// <see cref="Definitions.EntityDefinition.ClipHitboxes"/>.</summary>
    /// <returns>Whether they have one.</returns>
    public bool TryGetHitbox(EntityId who, out Hitbox hitbox)
    {
        if (!TryGet(who, _runner.OnGround.HitboxKind, out hitbox))
        {
            return false;
        }
        hitbox = _runner.OnGround.GetHitboxNow(who, hitbox);
        return true;
    }

    /// <summary>Whether anybody has ever had a <see cref="Hitbox"/> that <see cref="Hitbox.IsApart"/>: one with an offset, or a box. While nobody has, a search by hitboxes finds all that one by bodies would.</summary>
    public bool HasHitboxesApart => _runner.OnGround.HasHitboxesApart;

    /// <summary>The space at which others aim at somebody and in which they look for them: a <see cref="NewEntity.Hitbox"/> that <see cref="Hitbox.IsApart"/>, and for all others that of
    /// <see cref="TryGetTarget(EntityId, out TargetShape)"/>.</summary>
    /// <remarks>Ask <see cref="TryGetTarget(EntityId, out TargetShape)"/> for how far away somebody is and for walking up to them.</remarks>
    /// <exception cref="InvalidOperationException">The rule has asked to change their place in this call.</exception>
    public bool TryGetAim(EntityId who, out TargetShape target) =>
        (_runner.OnGround.HasHitboxesApart && TryGetPlace(who, out NavigationPlace place) && _runner.OnGround.TryGetHitboxApart(who, place.Position, out target)) || TryGetTarget(who, out target);

    /// <summary>Where a body stands.</summary>
    /// <exception cref="InvalidOperationException">It stands nowhere, or the rule has asked to change it in this call.</exception>
    public NavigationPlace GetPlace(EntityId body) => _runner.TryGetGivenPlace(body, out NavigationPlace given) ? given : Get(body, _runner.OnGround.PlaceKind);

    /// <summary>Where a body stands, if it does. Somebody away has the place to which they would return.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change it in this call.</exception>
    public bool TryGetPlace(EntityId body, out NavigationPlace place) => _runner.TryGetGivenPlace(body, out place) || TryGet(body, _runner.OnGround.PlaceKind, out place);

    /// <summary>The point where a body stands or a volume is, for whoever treats both alike.</summary>
    /// <returns>Whether the entity is there and is one of them.</returns>
    public bool TryGetPosition(EntityId thing, out Vector3 position)
    {
        position = default;
        if (!Exists(thing))
        {
            return false;
        }
        if (IsVolume(thing))
        {
            position = GetVolume(thing).Position;
            return true;
        }
        bool isThere = TryGetPlace(thing, out NavigationPlace place);
        position = place.Position;
        return isThere;
    }

    /// <summary>Where a body stands on the ground: the landing for somebody on a <see cref="Jump"/>, what is below for whoever a <see cref="Lift"/> holds in the air, and for all others where they
    /// are. Ask this to walk to somebody or to look for places around them.</summary>
    /// <inheritdoc cref="GetPlace" path="/exception"/>
    public NavigationPlace GetPlaceOnGround(EntityId body) =>
        !_runner.TryGetGivenPlace(body, out _) && _runner.TryGetGroundBelow(body, out NavigationPlace ground) ? ground : GetPlace(body);

    /// <summary>Where a body stands on the ground, as <see cref="GetPlaceOnGround"/> tells, if it stands somewhere. Ask this for where to put something that is made or left at
    /// somebody.</summary>
    /// <inheritdoc cref="TryGetPlace" path="/exception"/>
    public bool TryGetPlaceOnGround(EntityId body, out NavigationPlace place)
    {
        bool hasPlace = TryGetPlace(body, out place);
        if (hasPlace)
        {
            place = GetPlaceOnGround(body);
        }
        return hasPlace;
    }

    /// <summary>How a body faces where it stands, or an item on the ground is turned, as in <see cref="Turning"/>. It keeps that at rest.</summary>
    /// <exception cref="InvalidOperationException">It stands nowhere, or the rule has asked to change it in this call.</exception>
    public float GetFacing(EntityId body) =>
        !TryGet(body, _runner.OnGround.FacingKind, out float facing) && TryGetGround(body, out _) ? facing : Get(body, _runner.OnGround.FacingKind);

    /// <summary>Whether a body faces a point within an angle to either side, such as whom it is to strike. Heights do not count.</summary>
    /// <param name="body">Who faces it.</param>
    /// <param name="point">The point, in world coordinates.</param>
    /// <param name="maxRadians">How far it may be off to one side.</param>
    /// <inheritdoc cref="GetFacing" path="/exception"/>
    public bool IsFacing(EntityId body, Vector3 point, float maxRadians)
    {
        Turning.Toward(GetFacing(body), point - GetPlace(body).Position, maxRadians, out bool isFacing);
        return isFacing;
    }

    /// <summary>Where the bones of a body are that falls as a ragdoll or has come to rest as one, in world space and in the order of its
    /// skeleton. A host draws them between two steps by keeping the poses of the step before.</summary>
    /// <param name="body">The body.</param>
    /// <param name="poses">Gets a pose for each bone. It has room for <see cref="RagdollMotion.MostBones"/>.</param>
    /// <param name="count">How many bones it has.</param>
    /// <returns>Whether it falls or lies as a ragdoll.</returns>
    /// <exception cref="ArgumentException">The span is too short.</exception>
    [NoAllocation]
    public bool TryReadBones(EntityId body, Span<BonePose> poses, out int count) => _runner.Falls.TryReadBones(body, poses, out count);

    /// <summary>Whether a body falls as a ragdoll or has come to rest as one, so that <see cref="TryReadBones"/> reads its bones. It can be that of somebody living, see
    /// <see cref="TryGetRagdoll"/>.</summary>
    [NoAllocation]
    public bool IsRagdoll(EntityId body) => _runner.Falls.IsRagdoll(body);

    /// <summary>Whether somebody living is limp, see <see cref="Ragdoll"/>.</summary>
    /// <param name="body">Who.</param>
    /// <param name="ragdoll">Whether something moves them, and whether they have bones.</param>
    [NoAllocation]
    public bool TryGetRagdoll(EntityId body, out CurrentRagdoll ragdoll) => _runner.Falls.TryGetRagdoll(body, out ragdoll);

    /// <summary>The clip that somebody plays by <see cref="Orders.Animate"/>.</summary>
    public bool TryGetClip(EntityId body, out Orders.CurrentClip clip) => _runner.TryGetClip(body, out clip);
}
