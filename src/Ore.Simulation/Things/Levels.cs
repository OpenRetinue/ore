// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things.Moving;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Things;

/// <summary>The levels of a game with the things that stand in them, from <see cref="LevelRules.AddLevels"/>.</summary>
public sealed class Levels
{
    private readonly DefinitionCatalog<PlacedThing> _things;
    private readonly EntityDefinitions? _entities;
    private readonly Func<DefinitionId, EntityDefinition?>? _findChanged;
    private readonly ConditionalWeakTable<PlacedThing, EntityDefinition> _changed = [];
    private readonly ConditionalWeakTable<PlacedThing, NewEntity> _asNew = [];
    private readonly string _folder;
    private readonly List<Func<IEnumerable<DefinitionId>>> _otherNames = [];

    internal Levels(DefinitionCatalog<PlacedThing> things, EntityDefinitions? entities, string folder)
    {
        (_things, _entities, _folder) = (things, entities, folder);
        _findChanged = entities?.AddLayers(folder, "what", "rules");
        entities?.FindLayerOfThing = _findChanged;
    }

    /// <summary>The thing with an id, in any level, or null if there is none.</summary>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public PlacedThing? Find(DefinitionId id) => _things.TryGet(id, out PlacedThing? thing) ? thing : null;

    /// <summary>Lets commands and formulas name what is there at times only and what no level places, such as an actor of a scene, as they name a thing of a level.</summary>
    /// <param name="find">Gives the names that content has. It is asked while the content is checked.</param>
    public void AddNames(Func<IEnumerable<DefinitionId>> find)
    {
        ArgumentNullException.ThrowIfNull(find);
        _otherNames.Add(find);
    }

    internal IEnumerable<DefinitionId> OtherNames => _otherNames.SelectMany(static find => find());

    /// <summary>What is wrong with making something from an entity during play where a level could place it, as <see cref="Make(DefinitionId, EntityDefinition, Vector3, float)"/> does, or null.</summary>
    public string? FindFaultOf(DefinitionId name, EntityDefinition what, Vector3 at)
    {
        ArgumentNullException.ThrowIfNull(what);
        return what.IsItem || what.IsGroup || what.Projectile is not null || what.Body is null ? $"'{what.Id}' has no body, or is an item."
            : !WorldSize.Holds(at) ? WorldSize.Fault
            : FindFaultOfRules(new PlacedThing(name, at, new DefinitionReference<EntityDefinition>(what)));
    }

    /// <summary>Whether something that <see cref="Make(DefinitionId, EntityDefinition, Vector3, float)"/> makes could stand at a point of the world, see <see cref="WorldView.HasGroundFor(Physics.Shapes.CylinderShape, Vector3)"/>.</summary>
    public static bool CanStand(WorldView world, EntityDefinition what, Vector3 at)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(what);
        return WorldSize.Holds(at) && (what.Body is not { } body || world.HasGroundFor(body, at));
    }

    /// <summary>The same for somebody who is there.</summary>
    public static bool CanStand(WorldView world, EntityId who, Vector3 at)
    {
        ArgumentNullException.ThrowIfNull(world);
        return WorldSize.Holds(at) && world.HasGroundFor(who, at);
    }

    /// <summary>Something to create that no level places, as a level would have it, but in no group that its entity names.</summary>
    /// <param name="name">Its name in the world.</param>
    /// <param name="what">What it is.</param>
    /// <param name="at">Where it stands.</param>
    /// <param name="facing">How it faces there.</param>
    /// <exception cref="InvalidOperationException">The levels have no entities.</exception>
    public NewEntity Make(DefinitionId name, EntityDefinition what, Vector3 at, float facing)
    {
        NewEntity made = (_entities ?? throw new InvalidOperationException("These levels have no entities.")).Make(what, new NavigationPlace(at), facing);
        return made with { Name = name, Rules = [.. made.Rules.Where(static rule => rule is not BelongsTo)] };
    }

    /// <summary>Something to create without a body, which is there only to be seen: a prop of a scene, see <see cref="Staging.StagedProps"/>. It has none of the rules of its entity.</summary>
    /// <param name="name">Its name in the world.</param>
    /// <param name="what">What it looks like.</param>
    /// <exception cref="InvalidOperationException">The levels have no entities.</exception>
    public NewEntity MakeProp(DefinitionId name, EntityDefinition what) =>
        (_entities ?? throw new InvalidOperationException("These levels have no entities.")).MakeProp(what) with { Name = name };

    /// <summary>Whether a thing has life, so that it can be harmed and die. A volume of the level itself never has.</summary>
    public bool HasLife(PlacedThing thing)
    {
        ArgumentNullException.ThrowIfNull(thing);
        return thing.What is { } what && _entities!.HasLife(what.Definition);
    }

    /// <summary>Whether a thing has a rule of a kind from the start, of what it is made from or its own.</summary>
    public bool HasRule<TParameters>(PlacedThing thing)
        where TParameters : RuleParameters
    {
        ArgumentNullException.ThrowIfNull(thing);
        return FindRules<TParameters>(thing).Any();
    }

    /// <summary>The rules of a kind that a thing has from the start, of what it is made from or its own.</summary>
    public IEnumerable<TParameters> FindRules<TParameters>(PlacedThing thing)
        where TParameters : RuleParameters
    {
        ArgumentNullException.ThrowIfNull(thing);
        return RulesOf(thing).OfType<TParameters>();
    }

    /// <summary>The rules that content gives to a thing, of what it is made from or its own.</summary>
    internal IEnumerable<RuleParameters> RulesOf(PlacedThing thing) => _entities?.RulesOf(thing.Id, thing.What?.Id) ?? [];

    /// <summary>Creates everything that a level has from the start. Whatever else it needs, such as walls, is up to the game.</summary>
    /// <param name="world">A new world.</param>
    /// <param name="level">The name of the level: that of its file without <c>.json</c>, or of its folder.</param>
    /// <exception cref="ArgumentException">There is no such level, or nothing in it.</exception>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public void Create(World world, string level)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (PlacedThing thing in ThingsOf(level))
        {
            world.Create(Make(thing));
        }
    }

    /// <summary>Finds where the volumes and bodies of a level with <see cref="Blocks"/> can close the ground, such as its doors and crates, and where those that stand on a platform are
    /// at each of its stops. With them as the prepared obstacles of its navigation mesh, a door opens and closes without work. Without, the ground around it is built again each time.</summary>
    /// <param name="level">The name of the level, as in <see cref="Create"/>.</param>
    /// <returns>The boxes, each with a key of its thing and its stop, so that those of several levels go into one build. A game gives its own obstacles keys below 2^63.</returns>
    /// <exception cref="ArgumentException">There is no such level, or nothing in it.</exception>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public IReadOnlyDictionary<ulong, NavigationObstacle> FindObstacles(string level)
    {
        (PlacedThing Thing, NavigationObstacle Box)[] boxes = [.. FindBoxes(level)];
        var found = boxes.ToDictionary(static box => Platforms.KeyOfObstacle(box.Thing.Id.Value), static box => box.Box);
        foreach (PlacedThing platform in ThingsOf(level).Where(thing => StopsOf(thing).Any()))
        {
            Vector3 start = Platforms.GetVolume(platform, FirstStopOf(platform)).Position;
            (PlacedThing Thing, NavigationObstacle Box)[] aboard = FindAboard(platform, boxes);
            foreach ((string position, PlatformStop stop) in StopsOf(platform))
            {
                Vector3 way = Platforms.GetVolume(platform, stop).Position - start;
                foreach ((PlacedThing thing, NavigationObstacle box) in way == Vector3.Zero ? [] : aboard)
                {
                    found.Add(Platforms.KeyOfObstacle($"{thing.Id}/{platform.Id}/{position}"), box with { Center = box.Center + way });
                }
            }
        }
        return found;
    }

    private IEnumerable<(PlacedThing Thing, NavigationObstacle Box)> FindBoxes(string level)
    {
        foreach (PlacedThing thing in ThingsOf(level).Where(HasRule<Blocks>))
        {
            NewEntity made = Make(thing);
            if (made.Rules.OfType<Blocks>().FirstOrDefault(static rule => rule.Ground) is not { } blocks)
            {
                continue;
            }
            if (made.Volume is { } volume)
            {
                yield return (thing, new(volume.Position, volume.Shape.BoxAround.Size, volume.Shape.Facing));
            }
            else if (made is { Body: { } body, Place: { } place })
            {
                Vector3 size = blocks.Size ?? new Vector3(2 * body.Radius, body.Height, 2 * body.Radius);
                yield return (thing, new(place.Position + new Vector3(0, size.Y / 2, 0), size, made.Facing));
            }
        }
    }

    /// <summary>Finds the stops of the platforms of a level, for the build of its navigation mesh, which then has ground on each deck while the platform stands there, and the
    /// floor of each <see cref="LevelGround"/> that is walked. The ground of a deck on the way is prepared for what stands on it in the level and has <see cref="Blocks"/>. Leave the decks and these pieces out of the other ground.</summary>
    /// <param name="level">The name of the level, as in <see cref="Create"/>.</param>
    /// <param name="findSurface">Gives the surface of a thing's deck, in the frame of the thing. Where it gives null, and without it, the deck is flat, at the height of the
    /// thing and as wide as its volume. The surface of a piece of ground may be uneven, and joins the ground beside it only where the two meet.</param>
    /// <returns>The stops, with keys that a game does not give to ground of its own below 2^63.</returns>
    /// <inheritdoc cref="FindObstacles" path="/exception"/>
    public IReadOnlyDictionary<ulong, NavigationStop> FindStops(
        string level, Func<PlacedThing, (IReadOnlyList<Vector3> Vertices, IReadOnlyList<int> Triangles)?>? findSurface = null)
    {
        Dictionary<ulong, NavigationStop> found = [];
        (PlacedThing Thing, NavigationObstacle Box)[] boxes = [.. FindBoxes(level)];
        foreach (PlacedThing thing in ThingsOf(level))
        {
            (string Position, PlatformStop Stop)[] stops = [.. StopsOf(thing)];
            (IReadOnlyList<Vector3>, IReadOnlyList<int>)? deck = stops.Length == 0 ? null : findSurface?.Invoke(thing);
            NavigationObstacle[] aboard = stops.Length == 0 ? [] : ToDeck(thing, deck, FindAboard(thing, boxes));
            foreach ((string position, PlatformStop stop) in stops)
            {
                found.Add(Platforms.KeyOf(thing.Id, position), MakeStop(thing, $"{thing.Id} {position}", stop, deck) with { GivesWayToFloor = true, PreparedObstacles = aboard });
            }
            if (thing.IsVolume && _entities?.RulesOf(thing.Id, thing.What?.Id).OfType<LevelGround>().FirstOrDefault() is { Walked: true } ground)
            {
                (IReadOnlyList<Vector3>, IReadOnlyList<int>)? surface = findSurface?.Invoke(thing);
                found.Add(Platforms.KeyOfFloor(thing.Id), MakeStop(thing, thing.Id.Value, new PlatformStop(Joins: ground.Joins, Terrain: ground.Terrain), surface) with { HasRim = surface is null });
            }
        }
        return found;
    }

    private PlatformStop FirstStopOf(PlacedThing platform)
    {
        Mechanism mechanism = RulesOf(platform).OfType<Mechanism>().First();
        return RulesOf(platform).OfType<Platform>().First().StopAt(mechanism.Positions[mechanism.Start]);
    }

    // Where the platform is at the beginning.
    private (PlacedThing Thing, NavigationObstacle Box)[] FindAboard(PlacedThing platform, (PlacedThing Thing, NavigationObstacle Box)[] boxes)
    {
        Volume deck = Platforms.GetVolume(platform, FirstStopOf(platform));
        return [.. boxes.Where(box => deck.Shape.Contains(deck.Position, box.Thing.IsVolume ? box.Box.Center : box.Thing.At))];
    }

    // In the frame of the deck, which is the same at each stop.
    private NavigationObstacle[] ToDeck(
        PlacedThing platform, (IReadOnlyList<Vector3> Vertices, IReadOnlyList<int> Triangles)? surface, (PlacedThing Thing, NavigationObstacle Box)[] aboard)
    {
        NavigationStop stop = MakeStop(platform, platform.Id.Value, FirstStopOf(platform), surface);
        PlatformFrame frame = new(stop.Position, stop.YawRadians);
        return [.. aboard.Select(box => new NavigationObstacle(frame.ToDeck(box.Box.Center), box.Box.Size, box.Box.YawRadians - frame.Facing))];
    }

    private static NavigationStop MakeStop(PlacedThing thing, string name, PlatformStop stop, (IReadOnlyList<Vector3> Vertices, IReadOnlyList<int> Triangles)? surface)
    {
        Volume deck = Platforms.GetVolume(thing, stop);
        Vector3 at = stop.At ?? thing.At;
        NavigationStop flat = new()
        {
            Name = name,
            Vertices = OutlineOf(deck.Shape),
            Triangles = [.. Enumerable.Range(2, OutlineOf(deck.Shape).Length - 2).SelectMany(static corner => new[] { 0, corner - 1, corner })],
            Position = deck.Position with { Y = at.Y },
            YawRadians = deck.Shape.Facing,
            Joins = stop.Joins,
            Terrain = stop.Terrain?.Id.Value,
        };
        return surface is { } given ? flat with { Vertices = given.Vertices, Triangles = given.Triangles, Position = at, YawRadians = thing.Facing } : flat;
    }

    /// <summary>The key of the deck of a platform in the <see cref="Ore.Physics.ISolidGround"/> of the world, which moves the piece with this key along with the platform, and of the
    /// triangles of a <see cref="LevelGround"/>, which it takes away and puts back. A game that lets the dead fall, or shows bodies on the ground, adds the deck there as a piece of
    /// its own, in the frame of the thing, and removes it with its region. If the thing can be gone for good by then, the game takes the piece away as it adds it, and the rule of the
    /// thing puts it there.</summary>
    public static ulong KeyOfDeck(DefinitionId thing) => Platforms.KeyOfDeck(thing);

    /// <summary>The key of a stop of a platform in <see cref="FindStops"/>, by which the world opens and closes the ground there. It needs no content, so a tool can write the ground
    /// before the game is complete.</summary>
    /// <param name="thing">The id of the platform, as it is written in the level. Upper and lower case count.</param>
    /// <param name="position">The position of its mechanism, as it is written there.</param>
    public static ulong KeyOfStop(DefinitionId thing, string position) => Platforms.KeyOf(thing, position);

    /// <summary>The key of the floor of a <see cref="LevelGround"/> in <see cref="FindStops"/>, as <see cref="KeyOfStop"/> gives that of a platform.</summary>
    public static ulong KeyOfFloor(DefinitionId thing) => Platforms.KeyOfFloor(thing);

    /// <summary>For each stop of a platform at whose place others have one, by the thing and the position, the stops of those.</summary>
    internal Dictionary<(DefinitionId Thing, string Position), SharedStop[]> SharedStops { get; private set; } = [];

    /// <summary>Finds which stops lie at one place, so that nothing has to look for them during play.</summary>
    /// <returns>What is wrong with those where two platforms are at the beginning.</returns>
    internal IReadOnlyList<ContentProblem> FindSharedStops(IEnumerable<FoundValue<PlacedThing>> all)
    {
        var stops = all.Where(static one => one.Value.IsVolume)
            .SelectMany(one => StopsOf(one.Value), (one, at) => (One: one, at.Position, Volume: Platforms.GetVolume(one.Value, at.Stop)))
            .ToArray();
        List<ContentProblem> problems = [];
        Dictionary<(DefinitionId, string), SharedStop[]> found = [];
        for (int index = 0; index < stops.Length; index++)
        {
            var stop = stops[index];
            foreach (var other in stops.Take(index).Where(other => other.One.Value.Id != stop.One.Value.Id && LevelOf(other.One.Value) == LevelOf(stop.One.Value)
                && (other.Volume.Shape.Contains(other.Volume.Position, stop.Volume.Position) || stop.Volume.Shape.Contains(stop.Volume.Position, other.Volume.Position))))
            {
                SharedStop one = Share(stop.One.Value, stop.Position);
                SharedStop two = Share(other.One.Value, other.Position);
                if (one.Mechanism.Positions[one.Mechanism.Start] == one.Position && two.Mechanism.Positions[two.Mechanism.Start] == two.Position)
                {
                    problems.Add(stop.One.Problem(
                        $"Its stop '{one.Position}' lies where '{two.Thing}' has its stop '{two.Position}', and both are there at the beginning. Let one of them start elsewhere."));
                }
                found[(one.Thing, one.Position)] = [.. found.GetValueOrDefault((one.Thing, one.Position)) ?? [], two];
                found[(two.Thing, two.Position)] = [.. found.GetValueOrDefault((two.Thing, two.Position)) ?? [], one];
            }
        }
        SharedStops = found;
        return problems;

        SharedStop Share(PlacedThing thing, string position) => new(thing.Id, RulesOf(thing).OfType<Mechanism>().First(), position);
    }

    /// <summary>The stops of a thing that is a platform with a deck, or none.</summary>
    internal IEnumerable<(string Position, PlatformStop Stop)> StopsOf(PlacedThing thing)
    {
        IReadOnlyCollection<RuleParameters> rules = _entities is null ? [] : [.. _entities.RulesOf(thing.Id, thing.What?.Id)];
        return rules.OfType<Platform>().FirstOrDefault() is { Carries: true } platform && rules.OfType<Mechanism>().FirstOrDefault() is { } mechanism
            ? mechanism.Positions.Select(position => (position, platform.StopAt(position)))
            : [];
    }

    // Around the middle of the shape, in the order of the ground's triangles. Something round has 16 corners.
    private static Vector3[] OutlineOf(VolumeShape shape)
    {
        Vector3 half = shape.Size / 2;
        return shape.Kind == VolumeShapeKind.Box
            ? [new(-half.X, 0, -half.Z), new(-half.X, 0, half.Z), new(half.X, 0, half.Z), new(half.X, 0, -half.Z)]
            : [.. Enumerable.Range(0, 16).Select(corner => MathF.SinCos(corner * MathF.Tau / 16)).Select(turn => new Vector3(turn.Sin * half.X, 0, turn.Cos * half.Z))];
    }

    private PlacedThing[] ThingsOf(string level)
    {
        PlacedThing[] things = [.. _things.All.Where(thing => LevelOf(thing) == level)];
        return things.Length > 0 ? things : throw new ArgumentException($"There is nothing in a level '{level}'.", nameof(level));
    }

    internal IReadOnlyList<PlacedThing> All => _things.All;

    /// <summary>Takes down what is not as new of something that a level placed. Its name is left out.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">What was made of it.</param>
    /// <param name="thing">What the level places.</param>
    /// <param name="withAmounts">As in <see cref="EntityDefinitions.TakeRecord"/>.</param>
    /// <param name="asNew">What was made at first, if a game changed it.</param>
    internal ThingRecord? TakeRecord(WorldView world, EntityId who, PlacedThing thing, bool withAmounts, NewEntity? asNew)
    {
        if (_entities is not null && _entities.TryGet(world, who, out EntityDefinition? _))
        {
            // Without rules of its own or an amount it is as its definition says, and what that gives is kept already.
            asNew ??= thing.Rules is null && thing.Amount == 1 ? null : GetAsNew(thing);
            return _entities.TryTakeRecord(world, who, out ThingRecord? record, withAmounts, asNew) ? record with { Name = null } : null;
        }
        return world.TakeRecord(who, asNew ?? GetAsNew(thing), withAmounts) is { } changed ? RecordOf(thing) with { Record = changed } : null;
    }

    // Each save asks for it again.
    private NewEntity GetAsNew(PlacedThing thing) => _asNew.TryGetValue(thing, out NewEntity? made) ? made : _asNew.GetValue(thing, Make);

    /// <summary>Takes down something that no level places, to make it again where it is. Without a definition there is nothing to make it from.</summary>
    internal (ThingRecord Record, Vector3 At, float Facing)? TakeWhereItIs(WorldView world, EntityId who, bool withAmounts) =>
        _entities is not null && _entities.TryGet(world, who, out EntityDefinition? definition) && EntityDefinitions.FindSpot(world, who, definition) is { } spot
            ? (_entities.TakeRecord(world, who, withAmounts), spot.At, spot.Facing) : null;

    /// <summary>The definition of something that was taken down, or null if the content has none.</summary>
    internal EntityDefinition? FindDefinition(ThingRecord record) => _entities?.Find(record.Definition);

    internal NewEntity Make(ThingRecord record, Vector3 at, float facing, double secondsSince) => _entities!.Make(record, new NavigationPlace(at), facing, secondsSince);

    /// <summary>A record that says nothing yet. A place of a level is its own definition.</summary>
    internal static ThingRecord RecordOf(PlacedThing thing) => new(thing.What?.Id ?? thing.Id);

    /// <summary>What a level places, as the item that it was made with if there is one.</summary>
    internal NewEntity Make(PlacedThing thing, MadeItem? made) => made is not null && thing.What is not null && _entities?.Modifiers is { } modifiers
        ? AsPlaced(modifiers.Make(_entities, DefinitionOf(thing), made, new NavigationPlace(thing.At)), thing)
        : Make(thing);

    internal NewEntity Make(PlacedThing thing) => thing.Volume is { } volume
        ? new NewEntity
        {
            Name = thing.Id,
            Volume = volume.At(thing.At, thing.Facing),
            Rules = thing.Rules is null ? [] : [.. _findChanged!(thing.Id)!.Rules.Values],
        }
        : AsPlaced(_entities!.Make(DefinitionOf(thing), new NavigationPlace(thing.At), thing.Facing), thing);

    private static NewEntity AsPlaced(NewEntity made, PlacedThing thing) =>
        made with { Name = thing.Id, Item = made.Item is { } item ? item with { Count = thing.Amount } : null };

    // It stays the definition that the level names, also in a save.
    private EntityDefinition DefinitionOf(PlacedThing thing)
    {
        EntityDefinition what = thing.What!.Definition;
        return _findChanged!(thing.Id) is { } changed ? _changed.GetValue(thing, _ => what with { Rules = changed.Rules }) : what;
    }

    /// <summary>Why a game cannot add something to a region, as far as this does not depend on where it stands, or null if it can.</summary>
    internal Func<PlacedThing, string?> FindFaultOfAdded { get; set; } = static _ => null;

    /// <summary>What is wrong with the rules of something that is made from an entity and writes none itself, or null.</summary>
    internal Func<PlacedThing, string?> FindFaultOfRules { get; set; } = static _ => null;

    /// <summary>The name of the level that places a thing, as <see cref="Create"/> takes it.</summary>
    public string LevelOf(PlacedThing thing) => ContentGroups.Of(_things.PathOf(thing.Id), _folder);
}

/// <summary>The setup call for the levels of a game.</summary>
public static class LevelRules
{
    /// <summary>Adds the levels of a game: each is a file such as <c>levels/mine.json</c>, or a folder such as <c>levels/mine</c>, with a list
    /// of <see cref="PlacedThing"/>. Commands can name these things from then on.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="entities">What things are made from, from <see cref="EntityRules.AddEntities(GameSetup, EntityOptions?)"/>. Without it, levels
    /// have only volumes.</param>
    /// <param name="folder">The folder of the levels.</param>
    /// <param name="pieces">The pieces of the regions, from <see cref="RegionRules.AddPieces"/>. With them, a thing that names a piece of
    /// another region than its level is refused, and platforms join the regions of their stops.</param>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static Levels AddLevels(this GameSetup setup, EntityDefinitions? entities = null, string folder = "levels", RegionMap? pieces = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        DefinitionCatalog<PlacedThing> things = setup.Content.AddDefinitions<PlacedThing>(folder, check: FindFaults);
        setup.PlacedThings = things;
        if (pieces is not null)
        {
            string levels = folder.TrimEnd('/');
            setup.AddLastStep(() =>
            {
                PiecesByPlace places = new(Enumerable.Range(0, pieces.Pieces.Count).Select(pieces.GetPiece));
                return setup.Content.FindAll<PlacedThing>()
                    .Select(one => (One: one, Fault: one.Value.Piece is { } named
                        ? pieces.GetPiece(pieces.FindPiece(named.Id)).HoldsOnGround(one.Value.At) ? null : $"It stands outside its piece '{named.Id}', so the regions never make it."
                        : FindFaultOfPlace(pieces, places.FindAt(one.Value.At), ContentGroups.Of(things.PathOf(one.Value.Id), levels))))
                    .Where(static found => found.Fault is not null).Select(static found => found.One.Problem(found.Fault!));
            });
            setup.AddLastStep(() => setup.Content.FindAll<PlacedThing>()
                .Where(static one => one.Value.Piece is not null)
                .Select(one => (At: one, Level: ContentGroups.Of(things.PathOf(one.Value.Id), levels), Region: pieces.RegionNameOf(one.Value.Piece!.Id)))
                .Where(static one => one.Level != one.Region)
                .Select(static one => one.At.Problem(
                    $"'{one.At.Value.Piece!.Id}' is a piece of the region '{one.Region}', and the thing stands in the level '{one.Level}'.", ".piece")));
        }
        if (entities is not null)
        {
            setup.AddLastStep(() => setup.Content.FindAll<PlacedThing>().SelectMany(
                one => ThingFaults.Find([.. entities.RulesOf(one.Value.Id, one.Value.What?.Id)], one.Value.IsVolume, isEntity: one.Value.What is not null), (one, fault) => one.Problem(fault)));
            setup.AddLastStep(() => setup.Content.FindAll<PlacedThing>().SelectMany(
                one => ThingFaults.FindInBoarding(RulesOf(one.Value), RulesOf), (one, fault) => one.Problem(fault)));
        }
        setup.Content.AddNamesOf(
            things, static thing => [thing.Id], static id => new RoleOrThing(id), static id => $"'{id}' is not a role or a thing of a level.",
            () => setup.Facts.Roles.Append(PlaceName.Point).Select(static role => new DefinitionId(role)).Concat(setup.Levels!.OtherNames));
        setup.Facts.AddFunction(GameFunction.Of<RoleOrThing, RoleOrThing>("distance", FormulaType.Number, RoleOrThing.DistanceBetween));
        Levels made = setup.Levels = new Levels(things, entities, folder.TrimEnd('/'));
        setup.Commands.IsThing = id => things.TryGet(id, out _) || made.OtherNames.Contains(id);
        setup.AddLastStep(() => made.FindSharedStops(setup.Content.FindAll<PlacedThing>()));
        if (pieces is not null)
        {
            pieces.GetStops = () => things.All.Where(static thing => thing.IsVolume).Select(thing => made.StopsOf(thing)
                .Select(at => new RegionMap.StopPlace(
                    thing.Id, at.Position, at.Stop.At ?? thing.At, Platforms.GetVolume(thing, at.Stop).Position, (at.Stop.At is null ? thing.Piece : at.Stop.Piece)?.Id)).ToArray());
            setup.AddLastStep(() => FindStopsOutside(setup.Content.FindAll<PlacedThing>(), pieces));
        }
        ConcurrentDictionary<DefinitionId, string?> faultsOfRules = [];
        made.FindFaultOfAdded = FindFaultOfAdded;
        made.FindFaultOfRules = FindFaultOfRules;
        return made;

        string? FindFaultOfAdded(PlacedThing thing) =>
            thing.What is null || thing.IsVolume ? "Only something that is made from an entity, and is no volume, can be added."
            : thing.Rules is not null ? "It writes rules, which only a level can. Give them in its entity."
            : FindFaults(thing).FirstOrDefault()?.Message ?? FindFaultOfRules(thing);

        // It has the rules of its entity alone, so that one answer holds for all that are made from it.
        string? FindFaultOfRules(PlacedThing thing)
        {
            DefinitionId entity = thing.What!.Id;
            if (!faultsOfRules.TryGetValue(entity, out string? fault))
            {
                fault = ThingFaults.Find([.. RulesOf(thing)], isVolume: false, isEntity: true).FirstOrDefault();
                faultsOfRules[entity] = fault;
            }
            return fault;
        }

        // A level that is no region can have things in all of them.
        static string? FindFaultOfPlace(RegionMap map, List<Piece> at, string level) =>
            at.Count == 0 ? "It stands in no piece, so the regions never make it."
            : map.FindRegion(level) >= 0 && at.TrueForAll(piece => map.RegionNameOf(piece.Id) != level)
                ? $"It stands in '{at[0].Id}', a piece of the region '{map.RegionNameOf(at[0].Id)}', and in none of its level '{level}'."
            : null;

        IEnumerable<ContentProblem> FindStopsOutside(IEnumerable<FoundValue<PlacedThing>> all, RegionMap map) =>
            from one in all
            where one.Value.IsVolume
            from at in made.StopsOf(one.Value)
            where at.Stop.At is { } elsewhere && (at.Stop.Piece is { } named ? !named.Definition.Holds(elsewhere) : map.FindPieceAt(elsewhere) < 0)
            select one.Problem(at.Stop.Piece is { } piece
                ? $"The stop '{at.Position}' of '{one.Value.Id}' lies outside its piece '{piece.Id}'."
                : $"The stop '{at.Position}' of '{one.Value.Id}' lies in no piece, so nobody knows which region is there.");

        IEnumerable<RuleParameters> RulesOf(PlacedThing thing) => entities!.RulesOf(thing.Id, thing.What?.Id);

        IEnumerable<DefinitionFault> FindFaults(PlacedThing thing)
        {
            if (setup.Facts.Roles.Any(role => string.Equals(role, thing.Id.Value, StringComparison.OrdinalIgnoreCase)))
            {
                yield return new("$.id", $"'{thing.Id}' is the name of a role, so nobody would know who is meant.");
            }
            if (PlaceName.TryRead(thing.Id.Value, out _))
            {
                yield return new("$.id", $"'{thing.Id}' is the name of a place in abilities, so nothing in a level can have it.");
            }
            if (!WorldSize.Holds(thing.At))
            {
                yield return new("$.at", WorldSize.Fault);
            }
            if (thing.Volume is not null && !setup.Rules.HasVolumes)
            {
                yield return new("$.volume", $"The game has no volumes. Its rules need {nameof(RuleSchemaBuilder)}.{nameof(RuleSchemaBuilder.AddVolumes)}.");
            }
            if (thing.What?.Definition.Projectile is not null)
            {
                yield return new("$.what", $"'{thing.What}' is shot, so it cannot stand in a level.");
            }
            if (thing.ResetsOnLoad && thing.What?.Definition.IsItem == true)
            {
                yield return new("$.resetsOnLoad", "An item can be with somebody who keeps it in the save, so a load would make a second one.");
            }
            if (thing.Amount < 1 || (thing.Amount > 1 && thing.What?.Definition.IsItem != true))
            {
                yield return new("$.amount", "Only an item has an amount, from 1 on.");
            }
            else if (thing.What?.Definition is { IsItem: true } item && thing.Amount > item.Stack)
            {
                yield return new("$.amount", $"Only one pile lies there, and '{thing.What}' has a stack of {item.Stack}.");
            }
            if (thing.What is not null && entities is null)
            {
                yield return new("$.what", $"The levels were added without entities, so nothing can be made from '{thing.What}'.");
            }
            if (thing.What is null && thing.Rules is not null && entities is null)
            {
                yield return new("$.rules", "The levels were added without entities, so nothing in them can have rules.");
            }
        }
    }
}
