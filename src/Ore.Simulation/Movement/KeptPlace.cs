// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>A place that a rule remembers for longer than a step. It lies in the world, or on the deck of a platform and then goes along with it, also if that has not left yet.
/// <see cref="WorldView.Keep(in NavigationPlace)"/> makes one, <see cref="WorldView.TryKeepPlaceOf"/> one of where somebody stands, and <see cref="WorldView.TryGetKeptPlace"/> tells where it is now. It can be part of saved state, but a state that lasts beyond the world has to turn
/// it into a place of the world in <see cref="Rules.Rule{TParameters, TState}.GetLasting"/>.</summary>
[JsonConverter(typeof(KeptPlaceJsonConverter))]
public readonly record struct KeptPlace
{
    private const ulong Decks = 1UL << 63;

    /// <summary>A place that stays where it is in the world.</summary>
    public KeptPlace(NavigationPlace place) => Place = OffDecks(place);

    /// <summary>A place on the deck of a platform.</summary>
    /// <param name="platform">The platform.</param>
    /// <param name="offset">Where it is on the deck, as <see cref="PlatformFrame.ToDeck"/> gives it.</param>
    public KeptPlace(EntityId platform, Vector3 offset) => Place = new(offset, RegionOf(platform));

    /// <summary>The platform with which it goes, which may be gone, or the default for a place in the world.</summary>
    public EntityId Platform => PlatformOf(Place.Region);

    // On a deck it is the offset, with the platform as its region.
    internal NavigationPlace Place { get; init; }

    /// <summary>The region of all places on the deck of a platform. That of the default is for places of the world, since one without a region can be on a deck too.</summary>
    internal static NavigationRegion RegionOf(EntityId platform) => new(Decks | platform.Value);

    /// <summary>The platform on whose deck the places of a region are, or the default for ground of the world.</summary>
    internal static EntityId PlatformOf(NavigationRegion? region) => region is { Value: >= Decks and ulong deck } ? new(deck & ~Decks) : default;

    /// <summary>A place without what the simulation marks it with, for one that was taken from a rider.</summary>
    internal static NavigationPlace OffDecks(in NavigationPlace place) => place.Region is { Value: >= Decks } ? place with { Region = null } : place;

    /// <summary>A place marked as one on the ground where another one is.</summary>
    internal static NavigationPlace OnGroundOf(in NavigationPlace other, in NavigationPlace place) => PlatformOf(other.Region) == default ? OffDecks(place) : place with { Region = other.Region };
}

/// <summary>Writes a kept place as a <see cref="NavigationPlace"/>.</summary>
public sealed class KeptPlaceJsonConverter : JsonConverter<KeptPlace>
{
    private static readonly NavigationPlaceJsonConverter Places = new();

    /// <inheritdoc/>
    public override KeptPlace Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new() { Place = Places.Read(ref reader, typeof(NavigationPlace), options) };

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, KeptPlace value, JsonSerializerOptions options) => Places.Write(writer, value.Place, options);
}
