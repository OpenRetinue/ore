# A map in Godot

`MapGround` holds the ground of the game as maps show it, and a `MapView` draws floors of it. Several views share one ground, such as a minimap and a large map. The first map of a run takes some 10 ms, so make it under the loading screen.

```csharp
MapGround ground = new(host, explored, pieces, region => meshes[region].GetSurface(), pictures.All);
AddChild(ground);
MapView map = new(ground) { Size = new Vector2(240, 240) };
AddChild(map);
```

In each frame, say what it looks at and which floors it shows:

```csharp
map.Projection = new MapProjection(middle, facingOfCamera, pixelsPerMeter);
if (explored.TryFindLayer(middle, out ExploredLayer floor) && !map.Layers.Contains(floor))
{
    map.Layers = [floor];
}
```

- **The ground of a region** is asked for once, on another thread, also while the region is not loaded. So the function may read a file or a mesh that is there already, and touches neither the world nor a node. For a region that has none, or whose ground cannot be read yet, it returns null. If it throws, the log names the region. In both cases the map goes on without that ground, until you call `Reload` for the region.
- **What is explored** comes from [`ExploredRegions`](maps.md#explored-ground). In a game without exploration, call `AddExploration` with a `FindExplorers` that finds nobody, and set `UnexploredOpacity` of the style to 1.
- **Pictures made beforehand** come from `setup.AddMapPictures()` and the folder [`maps`](../content/map-pictures.md). Each is loaded while a view shows one of its floors.
- **`MapStyle`** has the colours, the width of the border and a place for a shader of your own.
- **Icons, frame and clicks** are yours. Lay them over the view, with the [markers](maps.md#markers-of-a-map) at the same projection.
