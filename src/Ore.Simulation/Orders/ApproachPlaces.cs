// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Answers for <see cref="ApproachRule"/> which places around a target are free, open or in the way of others. It only reads the
/// world.</summary>
internal sealed class ApproachPlaces(ClaimKind<PlaceAround> places, ClaimKind<PlaceAround> overlaps, ClaimKind<double> attackers)
{
    // In metres. The last one in a ring finds no way in if the places are as wide as the bodies.
    public const float SpareRoom = 0.03f;

    // How far two bodies may overlap and still both stand.
    public const float Touch = 0.02f;

    // Neighbours stand a little beside their places too, so the last ones cannot always get closer.
    public const float NearPlace = 0.25f;

    public const float LeastMove = 0.01f;

    private readonly ClaimKind<PlaceAround> _places = places;
    private readonly ClaimKind<PlaceAround> _overlaps = overlaps;
    private readonly ClaimKind<double> _attackers = attackers;

    public void FindFree(in Approacher who, List<PlaceAround> free)
    {
        Approach approach = who.Approach;
        who.World.TryGetBody(who.Owner, out CylinderShape body);
        PlaceAround wanted = PlaceAround.Toward(
            who.Middle, who.World.GetPlace(who.Owner).Position, approach.Distance, body.Radius + SpareRoom);
        PlacesAround.FindFree(who.World, _places, approach.Target, wanted, free, who.Rule, who.Owner);
    }

    // Where all places are taken they come near all the same, once, and wait there. Those who stand around the target can also shut off a place
    // that is open, so once they have tried all of them twice they wait until somebody else stands there.
    public static bool IsInVain(in Approacher who, in ApproachState state, bool isOpen, int count) =>
        state.Tried is > 0 and int tried && (!isOpen || (tried >= count && HasSameStanders(who, state.Vain)));

    // As long as the same people stand there, on the same ground, another look would end like the last one.
    public static bool HasSameStanders(in Approacher who, ApproachStanders? present, bool isOnTheWay = false) =>
        present is { } vain
        && FindStanders(who, isOnTheWay) is var now
        && Vector3.Distance(vain.Middle, now.Middle) <= LeastMove
        && now with { Middle = vain.Middle } == vain;

    public static ApproachStanders FindStanders(in Approacher who, bool isOnTheWay = false)
    {
        WorldView world = who.World;
        Vector3 middle = who.Middle;
        world.TryGetBody(who.Owner, out CylinderShape body);
        int count = 0;
        Vector3 around = SumStanders(who, middle, who.Approach.Distance + body.Radius, ref count);
        // Whoever is still on the way passes others all the time.
        Vector3 beside = isOnTheWay ? default : SumStanders(who, world.GetPlace(who.Owner).Position, 2 * body.Radius, ref count);
        return new(middle, around, beside, count, world.GroundAdditions);
    }

    /// <summary>How many are beside somebody, also those who walk or wait and are no standers.</summary>
    public static int CountBeside(in Approacher who)
    {
        who.World.TryGetBody(who.Owner, out CylinderShape body);
        using RentedList<EntityId> near = new();
        who.World.FindNear(who.World.GetPlace(who.Owner).Position, 2 * body.Radius, near.List);
        return near.List.Count;
    }

    private static Vector3 SumStanders(in Approacher who, Vector3 middle, float radius, ref int count)
    {
        WorldView world = who.World;
        using RentedList<EntityId> near = new();
        world.FindNear(middle, radius, near.List);
        Vector3 sum = Vector3.Zero;
        foreach (EntityId other in near.List)
        {
            if (other != who.Owner && other != who.Approach.Target && world.KeepsPlace(other)
                // Those who wait come and go with each look, and would wake each other without end.
                && !(ActorOrders.TryGetApproach(world, other, out CurrentApproach approach) && approach.Step == ApproachStep.Waits))
            {
                sum += world.GetPlace(other).Position;
                count++;
            }
        }
        return sum;
    }

    public bool HasOpenPlace(in Approacher who, Vector3 middle)
    {
        using RentedList<PlaceAround> open = new();
        FindFree(who, open.List);
        return LeaveOutTaken(who, middle, open.List);
    }

    // Whether the place where they had settled overlaps another. Once the target has left, both cannot get to theirs.
    public bool IsShared(in Approacher who, PlaceAround own)
    {
        foreach (PlaceAround other in who.World.GetClaimValues(who.Approach.Target, _places))
        {
            if (other != own && own.Overlaps(other))
            {
                return true;
            }
        }
        return false;
    }

    // Where somebody stands who claims no place, or not that one, nobody else gets in. If that is so everywhere, they may still go away.
    public static bool LeaveOutTaken(in Approacher who, Vector3 middle, List<PlaceAround> free)
    {
        WorldView world = who.World;
        world.TryGetBody(who.Owner, out CylinderShape body);
        using RentedList<EntityId> near = new();
        world.FindNear(middle, who.Approach.Distance + body.Radius, near.List);
        near.List.Remove(who.Owner);
        near.List.Remove(who.Approach.Target);
        using RentedList<PlaceAround> open = new();
        foreach (PlaceAround place in free)
        {
            if (!IsTaken(world, place.GetPosition(middle), body, near.List))
            {
                open.List.Add(place);
            }
        }
        if (open.List.Count > 0)
        {
            free.Clear();
            free.AddRange(open.List);
        }
        return open.List.Count > 0;
    }

    /// <summary>Whether somebody stands in a place who will stay there.</summary>
    public static bool IsTaken(in Approacher who, Vector3 position)
    {
        who.World.TryGetBody(who.Owner, out CylinderShape body);
        using RentedList<EntityId> near = new();
        who.World.FindNear(position, body.Radius, near.List);
        near.List.Remove(who.Owner);
        near.List.Remove(who.Approach.Target);
        return IsTaken(who.World, position, body, near.List);
    }

    private static bool IsTaken(WorldView world, Vector3 position, CylinderShape body, List<EntityId> near)
    {
        foreach (EntityId other in near)
        {
            world.TryGetBody(other, out CylinderShape shape);
            Vector3 way = world.GetPlace(other).Position - position;
            if (GroundRunner.LengthAlongGround(way) < body.Radius + shape.Radius - NearPlace
                && way.Y < body.Height && -way.Y < shape.Height
                && world.KeepsPlace(other))
            {
                return true;
            }
        }
        return false;
    }

    public PlaceAround ClaimedPlace(in Approacher who)
    {
        EntityId target = who.Approach.Target;
        ReadOnlySpan<HeldClaim> holders = who.World.GetClaims(target, _places);
        for (int index = 0; index < holders.Length; index++)
        {
            if (holders[index].Rule == who.Rule)
            {
                return who.World.GetClaimValues(target, _places)[index];
            }
        }
        throw new InvalidOperationException("The place that was claimed is not held.");
    }

    // Since it was chosen, others who chose in the same step may have claimed places close by, with a gap between that is too narrow for anybody.
    public PlaceAround FitBesideOthers(in Approacher who, Vector3 middle, in PlaceAround chosen, bool hasArrived)
    {
        EntityId target = who.Approach.Target;
        bool isTaken = false;
        foreach (PlaceAround other in who.World.GetClaimValues(target, _places))
        {
            isTaken |= chosen.Overlaps(other);
        }
        // Whoever is still on the way chooses anew by the ways to all places, with which attackers who come in rows strike sooner.
        if (isTaken && !hasArrived)
        {
            return chosen;
        }
        using RentedList<PlaceAround> free = new();
        PlacesAround.FindFree(who.World, _places, target, chosen, free.List, who.Rule, who.Owner);
        if (isTaken)
        {
            // Whoever already stood close to a narrow gap has arrived there without a step, and not in its middle.
            return LeaveOutTaken(who, middle, free.List)
                && Vector3.Distance(free.List[0].GetPosition(Vector3.Zero), chosen.GetPosition(Vector3.Zero)) <= NearPlace ? free.List[0] : chosen;
        }
        // Where they chose they take one place and spoil at most one more.
        int stillToChoose = who.World.GetClaims(target, _attackers).Length - who.World.GetClaims(target, _places).Length - who.World.GetClaims(target, _overlaps).Length - 1;
        if (free.List.Count - 2 >= stillToChoose)
        {
            return chosen;
        }
        return LeaveOutTaken(who, middle, free.List) ? free.List[0] : chosen;
    }

    // The middle between two who stand or have their places next to each other, the nearest one where nobody else stands yet, or else the one with the most room.
    public PlaceAround FindPlaceBetweenOthers(in Approacher who)
    {
        const float LeastRoom = 0.9f;
        WorldView world = who.World;
        world.TryGetBody(who.Owner, out CylinderShape body);
        NavigationPlace middle = world.GetPlaceOnGround(who.Approach.Target);
        PlaceAround wanted = PlaceAround.Toward(middle.Position, world.GetPlace(who.Owner).Position, who.Approach.Distance, body.Radius + SpareRoom);
        using RentedList<float> taken = new();
        AddDirectionsOfOthers(who, middle.Position, wanted, taken.List);
        if (taken.List.Count == 0)
        {
            return wanted;
        }
        taken.List.Sort();
        PlaceAround? best = null;
        (bool HasRoom, float Worth) most = default;
        for (int index = 0; index < taken.List.Count; index++)
        {
            float from = taken.List[index];
            float to = index + 1 < taken.List.Count ? taken.List[index + 1] : taken.List[0] + MathF.Tau;
            PlaceAround between = wanted with { Direction = Turning.Normalize((from + to) / 2) };
            NavigationPlace place = middle with { Position = between.GetPosition(middle.Position) };
            if (!world.TryStandNear(who.Owner, middle, ref place))
            {
                continue;
            }
            float room = Vector3.Distance(between.GetPosition(Vector3.Zero), (wanted with { Direction = from }).GetPosition(Vector3.Zero));
            bool hasRoom = room >= LeastRoom * body.Radius;
            (bool HasRoom, float Worth) worth = (hasRoom, hasRoom ? -MathF.Abs(Turning.Normalize(between.Direction - wanted.Direction)) : room);
            if (best is null || worth.CompareTo(most) > 0)
            {
                (best, most) = (between, worth);
            }
        }
        // Where the ground leaves nothing between them, in the place of the nearest.
        return best ?? wanted with { Direction = NearestTo(wanted.Direction, taken.List) };
    }

    private static float NearestTo(float wanted, List<float> directions)
    {
        float nearest = directions[0];
        foreach (float direction in directions)
        {
            nearest = MathF.Abs(Turning.Normalize(direction - wanted)) < MathF.Abs(Turning.Normalize(nearest - wanted)) ? direction : nearest;
        }
        return nearest;
    }

    private void AddDirectionsOfOthers(in Approacher who, Vector3 middle, in PlaceAround wanted, List<float> directions)
    {
        WorldView world = who.World;
        EntityId target = who.Approach.Target;
        world.TryGetBody(who.Owner, out CylinderShape body);
        using RentedList<EntityId> near = new();
        world.FindNear(middle, who.Approach.Distance + body.Radius, near.List);
        near.List.Remove(who.Owner);
        near.List.Remove(target);
        AddDirections(who, _places, wanted, near.List, directions);
        AddDirections(who, _overlaps, wanted, near.List, directions);
        foreach (EntityId other in near.List)
        {
            if (world.KeepsPlace(other))
            {
                directions.Add(PlaceAround.Toward(middle, world.GetPlace(other).Position, who.Approach.Distance, 0).Direction);
            }
        }
    }

    private static void AddDirections(in Approacher who, ClaimKind<PlaceAround> kind, in PlaceAround wanted, List<EntityId> near, List<float> directions)
    {
        EntityId target = who.Approach.Target;
        ReadOnlySpan<HeldClaim> holders = who.World.GetClaims(target, kind);
        ReadOnlySpan<PlaceAround> values = who.World.GetClaimValues(target, kind);
        for (int index = 0; index < holders.Length; index++)
        {
            if (holders[index].Rule != who.Rule)
            {
                // An archer far behind leaves the gap in front as it is.
                if (wanted.GetAngleTo(values[index]) is not null)
                {
                    directions.Add(values[index].Direction);
                }
                near.Remove(holders[index].Owner);
            }
        }
    }

    // Null if as many fit beside them where they stand.
    public PlaceAround? FindPlaceThatGivesRoom(in Approacher who)
    {
        Approach approach = who.Approach;
        who.World.TryGetBody(who.Owner, out CylinderShape body);
        Vector3 middle = who.Middle;
        Vector3 position = who.World.GetPlace(who.Owner).Position;
        PlaceAround here = PlaceAround.Toward(middle, position, approach.Distance, body.Radius + SpareRoom);
        using RentedList<PlaceAround> free = new();
        PlacesAround.FindFree(who.World, _places, approach.Target, here, free.List, who: who.Owner);
        int besideThem = free.List.Count;
        PlacesAround.FindFree(who.World, _places, approach.Target, here, free.List, who.Rule, who.Owner);
        return free.List.Count - 1 > besideThem
            && LeaveOutTaken(who, middle, free.List)
            && GroundRunner.LengthAlongGround(free.List[0].GetPosition(middle) - here.GetPosition(middle)) < 2 * here.Radius
                ? free.List[0] : null;
    }

    public ApproachRing RingOf(in Approacher who)
    {
        EntityId target = who.Approach.Target;
        ReadOnlySpan<HeldClaim> holders = who.World.GetClaims(target, _places);
        ReadOnlySpan<PlaceAround> values = who.World.GetClaimValues(target, _places);
        float sum = 0;
        for (int index = 0; index < holders.Length; index++)
        {
            if (holders[index].Rule != who.Rule)
            {
                sum += values[index].Direction + (who.World.TryGetWalk(holders[index].Owner, out _) ? MathF.Tau : 0);
            }
        }
        return new(sum, who.World.GroundAdditions);
    }

    // From middle to middle. Nearer than that they stand in the target, or their blow cannot begin.
    public static float LeastToStand(in Approacher who)
    {
        who.World.TryGetBody(who.Owner, out CylinderShape own);
        who.World.TryGetBody(who.Approach.Target, out CylinderShape other);
        return MathF.Max(own.Radius + other.Radius - Touch, who.Approach.LeastDistance);
    }

    // Two who are jammed into each other would both stay so once they keep their places. Of two who still walk, whoever has their place for
    // longer goes first, or neither would.
    public bool StandsFree(in Approacher who, Vector3 position)
    {
        WorldView world = who.World;
        world.TryGetBody(who.Owner, out CylinderShape body);
        bool isBefore = true;
        foreach (HeldClaim claim in world.GetClaims(who.Approach.Target, _places))
        {
            if (claim.Rule == who.Rule)
            {
                isBefore = false;
                continue;
            }
            if (world.TryGetBody(claim.Owner, out CylinderShape other)
                && world.TryGetPlace(claim.Owner, out NavigationPlace place)
                && GroundRunner.LengthAlongGround(place.Position - position) < body.Radius + other.Radius - Touch
                && (isBefore || !world.TryGetWalk(claim.Owner, out _)))
            {
                return false;
            }
        }
        return true;
    }
}
