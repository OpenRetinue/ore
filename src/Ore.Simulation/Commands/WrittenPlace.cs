// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Simulation.Commands;

/// <summary>The forms in which content can write a place.</summary>
[Flags]
public enum PlaceForms
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>A point of a level, as <c>[x, y, z]</c>.</summary>
    Point = 1,

    /// <summary>A role or a thing of a level.</summary>
    Name = 1 << 1,

    /// <summary>A bone, as <c>{ "of": "captain", "bone": "hand-r" }</c>.</summary>
    Bone = 1 << 2,

    /// <summary>Some metres from somebody by the way they face, as <c>{ "of": "captain", "forward": 2, "up": 1 }</c>.</summary>
    Meters = 1 << 3,

    /// <summary>A place on the ground before somebody, found once, as <c>{ "before": "captain", "meters": 2 }</c>.</summary>
    Before = 1 << 4,

    /// <summary>A place on the ground between two names, found once, as <c>{ "between": ["captain", "gate"], "share": 0.5 }</c>.</summary>
    Between = 1 << 5,

    /// <summary>A place between two names, bones or points that goes along with them, written as <see cref="Between"/>.</summary>
    BetweenBodies = 1 << 6,

    /// <summary>Where somebody was at a moment of a timeline, as <c>{ "of": "captain", "when": "hit" }</c>.</summary>
    Moment = 1 << 7,

    /// <summary>Those that are found once, from people or for a moment.</summary>
    FoundOnce = Before | Between | Moment,
}

/// <summary>A place as content has written it, for commands and for cameras.</summary>
public sealed class WrittenPlace
{
    private static readonly (PlaceForms Form, string Words)[] Words =
    [
        (PlaceForms.Name, "a role, a thing of a level"),
        (PlaceForms.Point, "a point [x, y, z]"),
        (PlaceForms.Bone, "'of' with 'bone'"),
        (PlaceForms.Meters, "'of' with metres in 'forward', 'right' and 'up'"),
        (PlaceForms.Before, "'before' with 'meters'"),
        (PlaceForms.Between, "'between' with two names and 'share' from 0 to 1"),
        (PlaceForms.BetweenBodies, "'between' with two names, bones or points and 'share' from 0 to 1"),
        (PlaceForms.Moment, "in a timeline 'of' with 'when'"),
    ];

    private readonly Vector3 _point;
    private readonly End? _first;
    private readonly End? _second;
    // How many metres before the one, or how much of the way from the first to the second.
    private readonly float _amount;

    private WrittenPlace(PlaceForms form, End? first = null, End? second = null, float amount = 0, Vector3 point = default) =>
        (Form, _first, _second, _amount, _point) = (form, first, second, amount, point);

    /// <summary>Which form it has.</summary>
    public PlaceForms Form { get; }

    /// <summary>The roles or things from which it is found.</summary>
    public IEnumerable<string> Names => new[] { _first?.Name, _second?.Name }.OfType<string>();

    /// <summary>The moment at which somebody was there, or null.</summary>
    public string? Moment { get; private init; }

    /// <summary>How many metres to the right, up and ahead of somebody it is, by the way they face, or null.</summary>
    public Vector3? Offset { get; private init; }

    /// <summary>Whether it is one of <see cref="PlaceForms.FoundOnce"/>.</summary>
    public bool IsFoundOnce => (Form & PlaceForms.FoundOnce) != 0;

    /// <summary>A point of a level that content has written where only a point can be.</summary>
    public static WrittenPlace FromPoint(Vector3 point) => new(PlaceForms.Point, point: point);

    /// <summary>Reads one, or gives null if it has none of the forms.</summary>
    /// <param name="text">What content has written.</param>
    /// <param name="forms">Those that it can have.</param>
    public static WrittenPlace? Read(string text, PlaceForms forms)
    {
        ArgumentNullException.ThrowIfNull(text);
        WrittenPlace? place = PointText.TryRead(text, out Vector3 point) ? FromPoint(point) : text.StartsWith('{') ? ReadObject(text, forms) : new(PlaceForms.Name, new(text, null));
        return place is not null && forms.HasFlag(place.Form) ? place : null;
    }

    /// <summary>Says for messages which places are taken, such as "a role, a thing of a level or a point [x, y, z]".</summary>
    public static string Describe(PlaceForms forms)
    {
        string[] words = [.. Words.Where(one => forms.HasFlag(one.Form)).Select(static one => one.Words)];
        return words.Length < 2 ? string.Concat(words) : $"{string.Join(", ", words[..^1])} or {words[^1]}";
    }

    /// <summary>Gives a name, or a place in which there are names, with other names.</summary>
    /// <param name="text">What content has written.</param>
    /// <param name="rename">Gives the new name of a role or a thing.</param>
    public static string Rename(string text, Func<string, string> rename)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(rename);
        return text.StartsWith('{') ? PersonNames.Rename(JsonElement.Parse(text), rename).GetRawText() : rename(text);
    }

    /// <summary>Finds it now: the point if it is one or is found once, and otherwise with whom it goes along. Null if somebody is not there, and for a <see cref="Moment"/>, which only whoever
    /// has kept the place knows.</summary>
    /// <param name="scope">Who has which role.</param>
    public PlaceOnBody? Find(FactScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (Form == PlaceForms.Point)
        {
            return new() { Point = scope.Origin?.FindPoint(_point) ?? _point };
        }
        if (Form == PlaceForms.Moment || _first?.FindAnchor(scope) is not { } first)
        {
            return null;
        }
        BodyAnchor? second = _second?.FindAnchor(scope);
        return _second is not null && second is null ? null
            : Form is PlaceForms.Before or PlaceForms.Between ? FindOnGround(scope.World, first.Of, second?.Of) is { } point ? new() { Point = point } : null
            : new() { First = Offset is { } offset ? first with { Offset = new() { Right = offset.X, Up = offset.Y, Ahead = offset.Z } } : first, Second = second, Share = _amount };
    }

    /// <summary>Finds from whom it is found, or from the first of two. Null for a point, or if they are not there.</summary>
    /// <param name="scope">Who has which role.</param>
    public EntityId? FindFirst(FactScope scope) => _first?.Find(scope);

    /// <summary>Finds a direction that content has written beside its places, such as that from which a light comes.</summary>
    /// <param name="written">The direction.</param>
    /// <param name="scope">As for <see cref="Find"/>.</param>
    public static Vector3 FindDirection(Vector3 written, FactScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return scope.Origin?.FindDirection(written) ?? written;
    }

    /// <summary>The same for how somebody faces.</summary>
    /// <param name="written">In radians.</param>
    /// <param name="scope">As for <see cref="Find"/>.</param>
    public static float FindFacing(float written, FactScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return written + (scope.Origin?.Facing ?? 0);
    }

    private Vector3? FindOnGround(WorldView world, EntityId first, EntityId? second)
    {
        if (!world.TryGetPosition(first, out _) || (second is { } one && !world.TryGetPosition(one, out _)))
        {
            return null;
        }
        (NavigationPlace place, float facing) = EntityMaker.PlaceAt(world, first);
        if (second is { } other)
        {
            return Vector3.Lerp(place.Position, EntityMaker.PlaceAt(world, other).Place.Position, _amount);
        }
        Vector3 point = place.Position + (_amount * new Vector3(MathF.Sin(facing), 0, MathF.Cos(facing)));
        return world.TryMoveAlong(default, place, point, out NavigationPlace reached) ? reached.Position : point;
    }

    private static WrittenPlace? ReadObject(string text, PlaceForms forms)
    {
        PlaceForm form;
        int members;
        try
        {
            JsonElement place = JsonElement.Parse(text);
            (form, members) = (place.Deserialize(PlaceFormJson.Default.PlaceForm)!, place.GetPropertyCount());
        }
        catch (JsonException)
        {
            return null;
        }
        float?[] meters = [form.Right, form.Up, form.Forward];
        int directions = meters.Count(static one => one is not null);
        return form switch
        {
            { Before: { } before, Meters: { } amount } when members == 2 && float.IsFinite(amount) => new(PlaceForms.Before, new(before, null), amount: amount),
            { Between: [var one, var other], Share: null or (>= 0 and <= 1) } when members == (form.Share is null ? 1 : 2) && ReadEnd(one) is { } first && ReadEnd(other) is { } second =>
                new(forms.HasFlag(PlaceForms.Between) && first.IsName && second.IsName ? PlaceForms.Between : PlaceForms.BetweenBodies, first, second, form.Share ?? 0.5f),
            { Of: { } of, Bone: { } bone } when members == 2 => new(PlaceForms.Bone, new(of, bone)),
            { Of: { } of, When: { } moment } when members == 2 => new(PlaceForms.Moment, new(of, null)) { Moment = moment },
            { Of: { } of } when directions > 0 && members == directions + 1 && meters.All(static one => float.IsFinite(one ?? 0)) =>
                new(PlaceForms.Meters, new(of, null)) { Offset = new(meters[0] ?? 0, meters[1] ?? 0, meters[2] ?? 0) },
            _ => null,
        };
    }

    private static End? ReadEnd(JsonElement end) => end.ValueKind is not (JsonValueKind.String or JsonValueKind.Object or JsonValueKind.Array) || Read(end.ToString(), PlaceForms.Name | PlaceForms.Bone | PlaceForms.Point) is not { } place ? null
        : place._first ?? new(null, null) { Point = place._point };

    // The simulation knows the bone only by its name.
    private sealed class End(string? name, string? bone)
    {
        private readonly DefinitionId _thing = DefinitionId.TryCreate(name, out DefinitionId id) ? id : default;

        public string? Name { get; } = name;

        public Vector3? Point { get; init; }

        public bool IsName => Name is not null && bone is null;

        public BodyAnchor? FindAnchor(FactScope scope) => Point is { } point ? new BodyAnchor(default, null) { Point = scope.Origin?.FindPoint(point) ?? point }
            : Find(scope) is { } who ? new(who, bone) : null;

        public EntityId? Find(FactScope scope) => Name is null ? null : scope.Has(Name) ? scope[Name] : scope.World.TryFind(_thing, out EntityId found) ? found : null;
    }
}

internal sealed record PlaceForm(string? Before, float? Meters, JsonElement[]? Between, float? Share, string? Of, string? Bone, string? When, float? Right, float? Up, float? Forward);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(PlaceForm))]
internal sealed partial class PlaceFormJson : JsonSerializerContext;
