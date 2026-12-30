// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Formations;
using Ore.Simulation.Orders;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Things.Using;

/// <summary>Where a party gathers before somebody uses a thing. What differs between things is here, and the course of it in <see cref="UseRule"/>.</summary>
/// <param name="Deck">The platform on which they gather, or the default for places in front of the thing.</param>
/// <param name="Places">Who goes where. Whoever is not in it is not waited for.</param>
internal readonly record struct UseGathering(EntityId Deck, IReadOnlyList<(EntityId Who, NavigationPlace Place)> Places)
{
    public static bool TryFindPlatform(WorldView world, EntityId lever, [NotNullWhen(true)] out Boarding? boarding, out EntityId platform)
    {
        boarding = Usables.Find(world, lever)?.Boards;
        platform = default;
        return boarding is not null && world.TryFind(boarding.Platform.Id, out platform) && !world.IsAway(platform) && world.IsVolume(platform);
    }

    /// <summary>Whether the platform of a lever stands where they board, and was not sent elsewhere.</summary>
    private static bool TryFindForBoarding(WorldView world, Mechanisms mechanisms, EntityId lever, [NotNullWhen(true)] out Boarding? boarding, out EntityId platform) =>
        TryFindPlatform(world, lever, out boarding, out platform)
            && mechanisms.TryGet(world, platform, out MechanismStatus status) && status.Position == boarding.In && status.Wanted == boarding.In;

    /// <summary>Finds where the party of the user goes before the thing is used, or returns false if nobody gathers.</summary>
    public static bool TryFind(WorldView world, Mechanisms mechanisms, EntityId user, EntityId thing, out UseGathering gathering)
    {
        gathering = default;
        if (TryFindForBoarding(world, mechanisms, thing, out Boarding? boarding, out EntityId platform))
        {
            Volume deck = world.GetVolume(platform);
            Vector3[] places = [.. boarding.GathersAt.Select(place => UseReach.PlaceOf(place, deck.Shape.BoxAround, deck.Position))];
            gathering = new(platform, FormationPlaces.FindInside(world, platform, Gathering.FindParty(world, user), places));
            return true;
        }
        if (Usables.Find(world, thing) is { GathersAt.Count: > 0 } && UseReach.Find(world, user, thing) is { } reach)
        {
            gathering = new(default, FormationPlaces.FindAt(world, reach.FindGatheringPlaces(), Gathering.FindParty(world, user)));
            return gathering.Places.Count > 0;
        }
        return false;
    }

    /// <summary>Whether what the thing needs is asked before they gather, and not only when it is used.</summary>
    public bool AsksFirst => Deck != default;

    /// <summary>Whether they stay until the platform leaves with them, and the thing is in reach from there wherever it is.</summary>
    public static bool Rides(WorldView world, EntityId user, EntityId thing) =>
        TryFindPlatform(world, thing, out _, out EntityId platform) && Gathering.IsOnDeck(world, user, platform);
}
