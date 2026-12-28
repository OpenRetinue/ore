// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Lets as many hold a <see cref="PlaceAround"/> on a target as have room beside each other. The game declares the claim with
/// <see cref="RuleSchemaBuilder.AddClaim{T}"/>, and the order to attack holds it. With <see cref="ClaimOptions.StaysWhileHeld"/>
/// nobody else gets the place of an attacker who is stunned. Whoever has a place should also keep it against walkers, with
/// <see cref="BodyMovement.Blocking"/>, or those who come later push them out of it.</summary>
public sealed class PlacesAround : ClaimFit<PlaceAround>
{
    private static readonly Refusal NoPlace = new("no place") { Kind = new("ore:no-place") };

    /// <summary>Lists the places that are free around a target, the nearest to the wanted direction first. Give them all to one
    /// <see cref="Walk"/>, which chooses the one with the shortest way.</summary>
    /// <param name="world">The world.</param>
    /// <param name="kind">The kind of claim that holds the places.</param>
    /// <param name="target">Who is in the middle.</param>
    /// <param name="wanted">The place that would be best. The others have its distance and its radius.</param>
    /// <param name="free">Gets the places, and is cleared first.</param>
    /// <param name="claimant">A rule whose own place counts as free, or the default.</param>
    /// <param name="who">Who is to stand there, or the default. Places are then left out where this body cannot stand, and those that the
    /// ground does not join to the target in a straight line, such as behind a wall. Others who stand there do not count.</param>
    /// <exception cref="ArgumentException">A number is not finite, or the distance is not positive.</exception>
    public static void FindFree(
        WorldView world,
        ClaimKind<PlaceAround> kind,
        EntityId target,
        in PlaceAround wanted,
        List<PlaceAround> free,
        EntityId claimant = default,
        EntityId who = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(free);
        if (!wanted.IsValid)
        {
            throw new ArgumentException($"Nobody can stand at {wanted}.", nameof(wanted));
        }
        free.Clear();
        ReadOnlySpan<HeldClaim> holders = world.GetClaims(target, kind);
        ReadOnlySpan<PlaceAround> values = world.GetClaimValues(target, kind);
        using RentedList<PlaceAround> takenRent = new();
        List<PlaceAround> taken = takenRent.List;
        for (int index = 0; index < values.Length; index++)
        {
            if (holders[index].Rule != claimant)
            {
                taken.Add(values[index]);
            }
        }
        NavigationPlace middle = who == default ? default : world.GetPlaceOnGround(target);
        bool isOpen = who == default || world.IsOpenAround(who, middle, wanted.Distance);
        using RentedList<PlaceAround> candidatesRent = new();
        List<PlaceAround> candidates = candidatesRent.List;
        if (wanted.GetAngleTo(wanted) is { } width and > 0)
        {
            using RentedList<(float From, float To)> closed = new();
            foreach (PlaceAround other in taken)
            {
                if (wanted.GetAngleTo(other) is { } angle)
                {
                    float from = TurnFromZero(other.Direction - angle);
                    closed.List.Add((from, from + (2 * angle)));
                }
            }
            if (!isOpen && !world.TryAddClosedGround(who, middle, wanted, closed.List))
            {
                int first = closed.List.Count;
                AddClosedGround(world, who, middle, wanted, width, closed.List);
                world.KeepClosedGround(who, middle, wanted, CollectionsMarshal.AsSpan(closed.List)[first..]);
            }
            AddSideBySide(wanted, width, closed.List, candidates);
        }
        else
        {
            candidates.Add(wanted);
        }
        SortByTurn(candidates, wanted.Direction);
        foreach (PlaceAround place in candidates)
        {
            if (!free.Contains(place) && !OverlapsAny(place, CollectionsMarshal.AsSpan(taken))
                && (isOpen || CanStand(world, who, middle, place)))
            {
                free.Add(place);
            }
        }
    }

    private static float TurnFromZero(float angle)
    {
        float turn = angle % MathF.Tau;
        return turn < 0 ? turn + MathF.Tau : turn;
    }

    // What is narrower than a quarter of a place may be missed. The directions that are looked at do not depend on the wanted one, or two who
    // choose in the same step would find different ends, and with them places that overlap.
    private static void AddClosedGround(
        WorldView world, EntityId who, in NavigationPlace middle, in PlaceAround wanted, float width, List<(float From, float To)> closed)
    {
        int count = (int)MathF.Ceiling(4 * MathF.Tau / width);
        float step = MathF.Tau / count;
        using RentedList<bool> open = new();
        for (int index = 0; index < count; index++)
        {
            open.List.Add(CanStand(world, who, middle, wanted with { Direction = index * step }));
        }
        for (int index = 0; index < count; index++)
        {
            if (!open.List[index])
            {
                float from = FindEnd(world, who, middle, wanted, (index - 1) * step, index * step, open.List[(index + count - 1) % count]);
                float to = FindEnd(world, who, middle, wanted, (index + 1) * step, index * step, open.List[(index + 1) % count]);
                float start = TurnFromZero(from);
                closed.Add((start, start + to - from));
            }
        }
    }

    private static float FindEnd(
        WorldView world, EntityId who, in NavigationPlace middle, in PlaceAround wanted, float beside, float closed, bool isBesideOpen)
    {
        const int Halvings = 6;
        float open = beside;
        for (int halving = 0; isBesideOpen && halving < Halvings; halving++)
        {
            float half = (open + closed) / 2;
            (open, closed) = CanStand(world, who, middle, wanted with { Direction = half }) ? (half, closed) : (open, half);
        }
        return open;
    }

    // Fills what is free as near to the wanted direction as it goes without losing one of the places that fit.
    private static void AddSideBySide(in PlaceAround wanted, float width, List<(float From, float To)> closed, List<PlaceAround> places)
    {
        if (closed.Count == 0)
        {
            places.Add(wanted);
            for (float turn = width; turn <= MathF.PI; turn += width)
            {
                places.Add(Turned(wanted, turn));
                places.Add(Turned(wanted, -turn));
            }
            return;
        }
        closed.Sort();
        float end = closed[0].To;
        foreach ((float _, float to) in closed)
        {
            end = Math.Max(end, to - MathF.Tau);
        }
        for (int index = 1; index <= closed.Count; index++)
        {
            float next = index < closed.Count ? closed[index].From : closed[0].From + MathF.Tau;
            AddSideBySide(wanted, width, end, next - end, places);
            end = index < closed.Count ? Math.Max(end, closed[index].To) : end;
        }
    }

    private static void AddSideBySide(in PlaceAround wanted, float width, float from, float room, List<PlaceAround> places)
    {
        const float Rounding = 1e-4f;
        if (room < -Rounding)
        {
            return;
        }
        room = Math.Max(room, 0);
        float turn = TurnFromZero(wanted.Direction - from);
        float nearest = turn <= room ? turn : turn - room <= MathF.Tau - turn + Rounding ? room : 0;
        int more = (int)MathF.Floor((room / width) + Rounding);
        int number = (int)MathF.Floor(nearest / width);
        float beyond = nearest - (number * width), spare = Math.Max(0, room - (more * width));
        if (beyond > spare)
        {
            (number, beyond) = number < more && width - beyond < beyond - spare ? (number + 1, 0) : (number, spare);
        }
        nearest = (number * width) + beyond;
        for (int index = more; index >= 0; index--)
        {
            places.Add(Turned(wanted, nearest - turn + ((index - number) * width)));
        }
    }

    private static PlaceAround Turned(in PlaceAround place, float turn) => place with { Direction = Turning.Normalize(place.Direction + turn) };

    private static bool CanStand(WorldView world, EntityId who, in NavigationPlace middle, in PlaceAround around)
    {
        NavigationPlace place = middle with { Position = around.GetPosition(middle.Position) };
        return world.TryStandNear(who, middle, ref place);
    }

    // The least turn from the wanted direction first, and those that turn as much in the order they were listed, whatever the rounding.
    private static void SortByTurn(List<PlaceAround> places, float direction)
    {
        const float Rounding = 1e-4f;
        for (int index = 1; index < places.Count; index++)
        {
            PlaceAround place = places[index];
            float turn = Math.Abs(Turning.Normalize(place.Direction - direction)) + Rounding;
            int at = index;
            while (at > 0 && Math.Abs(Turning.Normalize(places[at - 1].Direction - direction)) > turn)
            {
                places[at] = places[at - 1];
                at--;
            }
            places[at] = place;
        }
    }

    /// <inheritdoc/>
    protected internal override Refusal? Check(
        EntityId target, ReadOnlySpan<PlaceAround> present, in PlaceAround wanted, WorldView world) =>
        !wanted.IsValid ? new Refusal($"nobody can stand at {wanted}") { IsMistake = true }
            : !wanted.StandsThere && OverlapsAny(wanted, present) ? NoPlace
            : null;

    private static bool OverlapsAny(in PlaceAround place, ReadOnlySpan<PlaceAround> others)
    {
        foreach (PlaceAround other in others)
        {
            if (place.Overlaps(other))
            {
                return true;
            }
        }
        return false;
    }
}
