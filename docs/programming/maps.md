# Maps

What a map shows: the ground that was seen, and what is marked on it. [A map in Godot](godot-maps.md) draws the ground.

## Explored ground

`setup.AddExploration(map, options)` lets a game remember which ground was seen. Call `Begin` of the `ExploredRegions` that it returns for each new or loaded world.

- **`FindExplorers`** says who uncovers, such as whoever is led or every member of the party. The other options say how far, how large a square is, whether walls hide what is behind them, and how many lines of sight a step may check. With `Places`, conditions can ask [`explored(name)`](../content/formulas.md#functions).
- **`GetDegree`** says how far the ground at a place was uncovered, from 0 to 1. A square keeps the highest degree that it had.
- **`AreaExplored`** tells the floor and the squares that are new. Draw only these again:

```csharp
byte[] degrees = new byte[squares.Width * squares.Depth];
explored.CopyDegrees(world.View, layer, squares, degrees);
```

`GetBounds` gives all squares of a floor, and `Layers` lists the floors.

## Markers of a map

`MapMarkers` of `Ore.Presentation` collects what a map shows, from sources that you choose. For each thing you say the kind as which it is shown, or `default` to leave it out. Icons, colours and the frame are yours.

```csharp
DefinitionId friend = new("friend"), enemy = new("enemy"), goal = new("goal");
MapMarkers map = new(
[
    new NearMarkers((view, who, other) => AreTogether(view, who, other) && AreOnOneFloor(view, who, other) ? friend : default),
    new KnownMarkers(awareness, FindParty, (view, who, known) => AreTogether(view, who, known.Other) ? default : enemy),
    new QuestMarkers(log, (view, who, place) => goal, ways),
]);
```

- **`NearMarkers`** shows whoever is near, and items and volumes if you switch them on. **`KnownMarkers`** shows whom the party has noticed, and once they are out of sight where they were last known. Give enemies only to the second: from both they would have two markers, and the first also shows those whom nobody has noticed.
- **`QuestMarkers`** shows where the open tasks lead. `WalkTo` is the way out if that is in another region.
- **`LeastExplored`** of a source leaves out what is on unexplored ground. Give `MapMarkers` the `ExploredRegions` then.
- **`Key`** stays the same for as long as it is the same thing, so you can fade a marker whose key is gone.
- For markers of your own, derive from `MapMarkerSource`.

"Near" is a ball, so it reaches other floors. This leaves them out:

```csharp
bool AreOnOneFloor(WorldView view, EntityId one, EntityId other) =>
    explored.TryFindLayer(view.GetPlace(one).Position, out ExploredLayer floor)
    && explored.TryFindLayer(view.GetPlace(other).Position, out ExploredLayer otherFloor) && floor == otherFloor;
```

`MapProjection` turns places into points of the map and back, such as for a click. `MapFrame` holds what is outside at the edge and says in which direction it lies:

```csharp
map.Find(view, focus, markers);
MapProjection projection = new(focus.Middle, facingOfCamera, pixelsPerMeter);
foreach (MapMarker marker in markers)
{
    Draw(marker, frame.Place(projection.ToMap(marker.WalkTo ?? marker.At)));
}
```
