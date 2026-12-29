// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using Godot;
using Ore.Navigation;
using Ore.Presentation.Loading;
using Ore.Presentation.Maps;
using Ore.Simulation;
using Ore.Simulation.Exploration;
using Ore.Simulation.Regions;

namespace Ore.Godot;

/// <summary>
/// The ground of a game as maps show it: what can be walked, pictures made beforehand, and which of it is explored. Several <see cref="MapView"/>s share one, such as a minimap and a
/// large map. Add it to the tree and keep it, also while no map is open.
/// </summary>
/// <remarks>It makes what a view needs once, spread over frames, and keeps the ground of a region for as long as it lives. A floor is seen once it is known what of it is explored.</remarks>
public sealed partial class MapGround : Node
{
    private readonly record struct Made(string Region, Dictionary<ExploredLayer, FloorShape>? Floors, Exception? Error);

    private readonly WorldHost _host;
    private readonly ExploredRegions _explored;
    private readonly RegionMap _map;
    private readonly Func<string, GroundSurface?>? _findSurface;
    private readonly LoadWorker<string, string, Made>? _worker;
    private readonly Dictionary<ExploredLayer, MapFloor> _floors = [];
    private readonly Dictionary<ExploredLayer, List<MapFloor.Picture>> _pictures = [];
    private readonly HashSet<string> _asked = [];
    private readonly HashSet<string> _missing = [];

    // Asked for and not answered yet, with whether to ask once more if the answer is that there is no ground.
    private readonly Dictionary<string, bool> _waiting = [];
    private readonly Queue<(ExploredLayer Layer, FloorShape Shape)> _toMake = [];
    private World? _world;
    private IDisposable? _listener;
    private string? _loading;

    // What an earlier load of it gave.
    private Resource? _held;

    /// <param name="host">Which shows the world.</param>
    /// <param name="explored">What of the ground was seen.</param>
    /// <param name="map">The pieces of the regions.</param>
    /// <param name="findSurface">
    /// Gives the ground of a region by its name, such as that of its navigation mesh, or null if it has none. It is asked once for each region, also for one that is not loaded, so it can read
    /// a file. Without it only the pictures are shown.
    /// <para>It runs on another thread beside the game. It may read files and what never changes, such as a mesh that is loaded already, and touches neither the world nor its navigator, nor a node or a resource of
    /// Godot. What it throws is written to the log with the region, whose ground is then missing until <see cref="Reload"/>.</para>
    /// </param>
    /// <param name="pictures">The pictures made beforehand, from <see cref="MapPictureRules.AddMapPictures"/>. Each is loaded while a view shows one of its floors.</param>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public MapGround(WorldHost host, ExploredRegions explored, RegionMap map, Func<string, GroundSurface?>? findSurface, IEnumerable<MapPicture>? pictures = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(explored);
        ArgumentNullException.ThrowIfNull(map);
        (_host, _explored, _map, _findSurface) = (host, explored, map, findSurface);
        // The worker asks for floors, which are made at the first question.
        _ = explored.Layers;
        foreach (MapPicture picture in pictures ?? [])
        {
            HashSet<ExploredLayer> layers = [];
            MapFloor.Picture shared = new(picture);
            foreach (var piece in picture.Pieces)
            {
                ExploredLayer layer = new(_map.GetRegionName(_map.RegionOf(_map.FindPiece(piece.Id))), piece.Definition.Floor);
                if (layers.Add(layer))
                {
                    if (!_pictures.TryGetValue(layer, out List<MapFloor.Picture>? found))
                    {
                        _pictures.Add(layer, found = []);
                    }
                    found.Add(shared);
                }
            }
        }
        if (findSurface is not null)
        {
            _worker = new(Make, static _ => { }, TimeSpan.FromSeconds(5), "Map");
        }
        // A large map is often opened in a pause.
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>
    /// Asks again for the ground of a region that gave none or failed, such as once it is loaded. If the first answer is still on its way, it asks again only if that one brings no ground.
    /// For a region whose ground is there, or that no view needed yet, it does nothing.
    /// </summary>
    public void Reload(string region)
    {
        ArgumentNullException.ThrowIfNull(region);
        if (_missing.Remove(region))
        {
            Load(region);
        }
        else if (_waiting.ContainsKey(region))
        {
            _waiting[region] = true;
        }
    }

    public override void _EnterTree()
    {
        _host.WorldShown += OnWorldShown;
        if (_host.World is { } world)
        {
            OnWorldShown(world);
        }
    }

    public override void _ExitTree()
    {
        _host.WorldShown -= OnWorldShown;
        _listener?.Dispose();
        (_listener, _world) = (null, null);
    }

    public override void _Process(double delta)
    {
        // One of these at most in a frame.
        if (!TryMakeFloor() && !TryTakePicture())
        {
            TakeMade();
        }
        if (_world is { } world)
        {
            foreach (MapFloor floor in _floors.Values)
            {
                if (floor.Uses > 0)
                {
                    floor.Update(_explored, world);
                }
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _worker?.Dispose();
            if (_loading is not null)
            {
                // Godot keeps what was asked for until it is fetched.
                ResourceFetching.Fetch(_loading);
                _loading = null;
            }
        }
        base.Dispose(disposing);
    }

    /// <summary>Begins to hold what a view needs of a floor, until <see cref="Release"/>.</summary>
    /// <exception cref="ArgumentException">There is no such floor.</exception>
    internal MapFloor Use(in ExploredLayer layer)
    {
        MapFloor floor = FloorOf(layer);
        // While no view used it, it was not read, and it may show another world.
        if (floor.Uses++ == 0 && _world is { } world)
        {
            floor.Update(_explored, world);
        }
        Ask(layer.Region);
        return floor;
    }

    internal void Release(MapFloor floor)
    {
        floor.Uses--;
        foreach (MapFloor.Picture picture in floor.Pictures)
        {
            if (!IsInUse(picture))
            {
                picture.Drop();
            }
        }
    }

    private void Ask(string region)
    {
        if (_worker is not null && _asked.Add(region))
        {
            Load(region);
        }
    }

    private void Load(string region)
    {
        _waiting[region] = false;
        _worker!.Load(region, region);
    }

    // On the worker.
    private Made Make(string region, CancellationToken cancellationToken)
    {
        try
        {
            return new(region, _findSurface!(region) is { } surface ? FloorShape.Split(surface, _explored, cancellationToken) : null, null);
        }
        catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new(region, null, error);
        }
    }

    private void TakeMade()
    {
        if (_worker?.TryTake(static _ => true, out _, out Made made) != true)
        {
            return;
        }
        _waiting.Remove(made.Region, out bool asksAgain);
        if (made.Error is { } error)
        {
            GD.PushError($"The map goes on without the ground of the region '{made.Region}': {error}");
        }
        if (made.Floors is null)
        {
            if (asksAgain)
            {
                Load(made.Region);
            }
            else
            {
                _missing.Add(made.Region);
            }
            return;
        }
        foreach ((ExploredLayer layer, FloorShape shape) in made.Floors)
        {
            _toMake.Enqueue((layer, shape));
        }
    }

    private bool TryMakeFloor()
    {
        if (!_toMake.TryDequeue(out (ExploredLayer Layer, FloorShape Shape) next))
        {
            return false;
        }
        FloorOf(next.Layer).Add(next.Shape);
        return true;
    }

    // One after the other, since many loads at once can freeze Godot, see ResourceFetching.
    private bool TryTakePicture()
    {
        if (_loading is null)
        {
            foreach (MapFloor floor in _floors.Values)
            {
                foreach (MapFloor.Picture picture in floor.Pictures)
                {
                    if (floor.Uses > 0 && picture is { Texture: null, HasFailed: false })
                    {
                        _loading = picture.Made.Image;
                        _held = ResourceFetching.HoldAgain(_loading);
                        ResourceLoader.LoadThreadedRequest(_loading, nameof(Texture2D));
                        return false;
                    }
                }
            }
            return false;
        }
        if (ResourceLoader.LoadThreadedGetStatus(_loading) == ResourceLoader.ThreadLoadStatus.InProgress)
        {
            return false;
        }
        var texture = ResourceFetching.Fetch(_loading) as Texture2D;
        foreach (List<MapFloor.Picture> pictures in _pictures.Values)
        {
            foreach (MapFloor.Picture picture in pictures)
            {
                if (picture.Made.Image != _loading || picture.Texture is not null || picture.HasFailed)
                {
                    continue;
                }
                if (texture is null)
                {
                    picture.HasFailed = true;
                    GD.PushError($"The map goes on without the picture '{picture.Made.Id}', whose image '{_loading}' could not be loaded.");
                }
                else if (IsInUse(picture))
                {
                    picture.Take(texture);
                }
            }
        }
        (_loading, _held) = (null, null);
        return true;
    }

    private MapFloor FloorOf(in ExploredLayer layer)
    {
        if (!_floors.TryGetValue(layer, out MapFloor? floor))
        {
            floor = new(_explored, layer);
            floor.Pictures.AddRange(_pictures.GetValueOrDefault(layer) ?? []);
            _floors.Add(layer, floor);
        }
        return floor;
    }

    private bool IsInUse(MapFloor.Picture picture)
    {
        foreach (MapFloor floor in _floors.Values)
        {
            if (floor.Uses > 0 && floor.Pictures.Contains(picture))
            {
                return true;
            }
        }
        return false;
    }

    private void OnWorldShown(World world)
    {
        _listener?.Dispose();
        _world = world;
        _listener = world.Events.Listen<AreaExplored>(told =>
        {
            if (_floors.TryGetValue(told.Event.Layer, out MapFloor? floor))
            {
                floor.Note(told.Event.Squares);
            }
        });
        foreach (MapFloor floor in _floors.Values)
        {
            floor.NoteAll();
        }
    }
}
