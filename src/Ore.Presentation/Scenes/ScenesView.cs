// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Scenes;

/// <summary>Tells a game what the player may do while scenes run, and where a scene has the picture look. It keeps the scenes that it reads, and between two pictures the places of the cameras that go along with
/// somebody.</summary>
public sealed class ScenesView
{
    private readonly LevelScenes _scenes;
    private readonly Func<WorldView, EntityId, Vector3?> _positionOf;
    private readonly Func<WorldView, EntityId, string, Vector3?>? _bonePositionOf;
    private readonly List<RunningScene> _running = [];
    private readonly List<SceneCamera> _cameras = [];
    private readonly FollowedPlaces _places = new();

    // What it looks at, where it is and what is sharp.
    private const int PartsOfAView = 3;

    /// <param name="scenes">The scenes of the game.</param>
    /// <param name="positionOf">Gives the point of a thing that is not a volume where a camera looks, such as the chest of somebody, or null if it is nowhere. It is also where a
    /// camera is that looks from there. Give it as the last step of the world has it, such as from <see cref="WorldView.TryGetPlace"/>: what lies between two steps is found here.</param>
    /// <param name="bonePositionOf">Gives where a bone of a body is drawn in the picture, or null if there is none with this name. Without it, or for null, the camera looks at the body.</param>
    public ScenesView(LevelScenes scenes, Func<WorldView, EntityId, Vector3?> positionOf, Func<WorldView, EntityId, string, Vector3?>? bonePositionOf = null)
    {
        ArgumentNullException.ThrowIfNull(scenes);
        ArgumentNullException.ThrowIfNull(positionOf);
        (_scenes, _positionOf, _bonePositionOf) = (scenes, positionOf, bonePositionOf);
    }

    /// <summary>Tells whether a scene holds any of the party, so that the game does not take orders, keys and clicks for them.</summary>
    /// <param name="world">The world.</param>
    /// <param name="party">The members of the party.</param>
    public bool HasNoControl(WorldView world, IReadOnlyList<EntityId> party)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(party);
        for (int index = 0; index < party.Count; index++)
        {
            if (world.Has(party[index], _scenes.Holds))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Tells whether the player may skip a scene that runs now.</summary>
    /// <param name="world">The world.</param>
    /// <param name="by">Who skips it, such as the one the player controls.</param>
    public bool CanSkip(World world, EntityId by) => FindSkippable(world, by) is not null;

    /// <summary>Asks for the end of the first scene that the player may skip. It is done in the next step of the world.</summary>
    /// <param name="world">The world.</param>
    /// <param name="by">Who skips it.</param>
    /// <param name="scene">The scene, if there is one.</param>
    public bool TrySkip(World world, EntityId by, out DefinitionId scene)
    {
        scene = default;
        if (FindSkippable(world, by) is not { } found)
        {
            return false;
        }
        scene = found;
        world.Request(_scenes.Skip, new SkipScene(world.Entity, found, by));
        return true;
    }

    /// <summary>Finds the shots that a scene has for somebody to see, with their points found now: the last is what counts, and before it are those from which the camera
    /// still flies there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">A member of the party, or the party.</param>
    /// <param name="shots">Gets them in place of what it has, or none if no scene has one, or if what it looks at is not there.</param>
    /// <param name="fraction">How far the picture is on its way from the step before the last to the last one, as for bodies. Without it, a camera that goes along moves only with
    /// the steps of the world.</param>
    public void FindShots(WorldView world, EntityId who, List<SceneShot> shots, float fraction = 1)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(shots);
        shots.Clear();
        _scenes.FindCameras(world, who, _cameras);
        _places.Begin(world, fraction);
        bool isCut = false;
        foreach (SceneCamera camera in _cameras)
        {
            FollowedPlaceKey key = new(camera.Scene, camera.Step, camera.Since, 0);
            if (FindPoint(world, camera.View, key) is not { } point)
            {
                shots.Clear();
                isCut = true;
                continue;
            }
            ShotPoint? start = camera.Start is { } begins ? FindPoint(world, begins, key with { Part = PartsOfAView }) : null;
            ShotPoint[] through = camera.Through.Count > 0 ? FindPassed(world, camera.Through, key with { Part = 2 * PartsOfAView }) : [];
            float elapsed = SecondsSince(world, camera.Since, fraction);
            bool flies = camera.Start is null ? !isCut : start is not null;
            shots.Add(new SceneShot(camera.Scene, point, camera.Since, elapsed, flies ? camera.Flight : null, through, camera.Returns) { Start = start });
            isCut = false;
        }
        if (isCut)
        {
            shots.Clear();
        }
    }

    /// <summary>Whether a light of the content has fog, so that a game can prepare for it.</summary>
    public bool HasFog => _scenes.HasFog;

    /// <summary>Whether a light of the content has fog of one of the two kinds, so that a game can prepare for a change between them.</summary>
    /// <param name="withEnds">Whether that between two ends is meant, or that with a density.</param>
    public bool HasFogOfKind(bool withEnds) => _scenes.HasFogOfKind(withEnds);

    /// <summary>Whether a scene of the content has a lamp, so that a game can prepare for it.</summary>
    /// <param name="castingShadows">Whether only one that casts shadows counts.</param>
    public bool HasLamps(bool castingShadows = false) => _scenes.HasLamps(castingShadows);

    internal void FindLamps(WorldView world, List<SceneLamp> found) => _scenes.FindLamps(world, found);

    /// <summary>What the scenes of the content call the sounds to which they give a name, so that a game can load them before one is played.</summary>
    public IReadOnlyCollection<string> SoundNames => _scenes.SoundNames;

    /// <summary>How many sounds with a name one scene of the content can have at once, so that a game can make its players before.</summary>
    /// <param name="withPlace">Whether those at a place are meant, or those from nowhere.</param>
    public int CountMostSounds(bool withPlace) => _scenes.CountMostSounds(withPlace);

    internal void FindAudio(WorldView world, List<SceneAudio> found) => _scenes.FindAudio(world, found);

    /// <summary>The kinds of sounds whose level a scene of the content changes, so that a game can prepare for them.</summary>
    public IReadOnlyCollection<string> KindsWithLevel => _scenes.KindsWithLevel;

    internal void FindAudioLevels(WorldView world, List<SceneAudioLevel> found) => _scenes.FindAudioLevels(world, found);

    /// <summary>What the scenes of the content tell scripts, one for each step, so that a game can check the names and the parameters as it starts.</summary>
    public IReadOnlyCollection<StepScript> Scripts => _scenes.Scripts;

    /// <summary>Whether a scene of the content has a script.</summary>
    public bool HasScripts => _scenes.Scripts.Count > 0;

    internal void FindScripts(WorldView world, List<SceneScript> found) => _scenes.FindScripts(world, found);

    internal CameraPlace FindPlace(WorldView world, in SceneScript script, string place) => _scenes.FindPlace(world, script, place);

    internal Lighting? FindLight(DefinitionId id) => _scenes.FindLight(id);

    internal void FindFades(WorldView world, EntityId who, List<SceneFade> found) => _scenes.FindFades(world, who, found);

    internal void FindLights(WorldView world, EntityId who, List<SceneLight> found) => _scenes.FindLights(world, who, found);

    /// <summary>How long something has gone on in the picture that began in a tick.</summary>
    internal static float SecondsSince(WorldView world, long since, float fraction) => Math.Max(0, world.Tick - since - 1 + fraction) / world.TicksPerSecond;

    /// <summary>How far a change is after some seconds.</summary>
    internal static float ShareOf(SceneChange change, float elapsed) => elapsed >= change.Seconds ? 1 : change.Easing.Ease(elapsed / change.Seconds);

    internal IEnumerable<DefinitionId> FindRunning(WorldView world)
    {
        FindRunning(world, _running);
        return _running.Select(one => one.Scene);
    }

    internal void FindRunning(WorldView world, List<RunningScene> found)
    {
        found.Clear();
        _scenes.FindRunning(world, found);
    }

    private ShotPoint[] FindPassed(WorldView world, IReadOnlyList<CameraView> through, FollowedPlaceKey key) =>
        [.. through.Select((view, index) => FindPoint(world, view, key with { Part = key.Part + (index * PartsOfAView) })).OfType<ShotPoint>()];

    private ShotPoint? FindPoint(WorldView world, in CameraView view, in FollowedPlaceKey key)
    {
        if (FindPosition(world, view.At, key) is not { } at)
        {
            return null;
        }
        Vector3? from = FindPosition(world, view.From, key with { Part = key.Part + 1 });
        return new ShotPoint(at, from == at ? null : from, view.FieldOfView, view.Roll) { ShareOfTime = view.ShareOfTime, Focus = FindFocus(world, view.Focus, key with { Part = key.Part + 2 }) };
    }

    private ShotFocus? FindFocus(WorldView world, in CameraFocus? focus, in FollowedPlaceKey key) =>
        focus is not { } asked ? null
        : asked.Meters is { } meters ? new(null, meters, asked.Blur)
        : FindPosition(world, asked.On, key) is { } on ? new(on, 0, asked.Blur) : null;

    // Where it was last if it is gone, and null if it never was anywhere.
    private Vector3? FindPosition(WorldView world, in CameraPlace asked, in FollowedPlaceKey key)
    {
        if (asked is { Point: { } fixedPoint, HeightOf: var of } && of == default)
        {
            return fixedPoint;
        }
        FollowedPlace place = _places.Get(key);
        return place.Known = FindNow(world, asked, place) ?? place.Known;
    }

    private Vector3? FindNow(WorldView world, in CameraPlace asked, FollowedPlace place)
    {
        if (asked.Point is { } point)
        {
            float height = world.TryGetPlace(asked.HeightOf, out NavigationPlace stands) && _positionOf(world, asked.HeightOf) is { } above ? above.Y - stands.Position.Y : 0;
            return point + new Vector3(0, height, 0);
        }
        if (asked.Of == default || !world.Exists(asked.Of))
        {
            return null;
        }
        if (asked.Bone is { } bone && _bonePositionOf?.Invoke(world, asked.Of, bone) is { } drawn)
        {
            return drawn;
        }
        if ((world.IsVolume(asked.Of) ? world.GetVolume(asked.Of).Position : _positionOf(world, asked.Of)) is not { } seen)
        {
            return null;
        }
        return seen + (asked.Offset is { } offset ? place.FindWayTo(world, asked.Of, offset, _places.Now) : place.FindWayInPicture(world, asked.Of, _places.Now));
    }

    private DefinitionId? FindSkippable(World world, EntityId by)
    {
        ArgumentNullException.ThrowIfNull(world);
        using RentedList<EntityId> plays = new();
        world.View.FindRules<PlayScene>(plays.List);
        foreach (EntityId play in plays.List)
        {
            DefinitionId scene = ((PlayScene)world.View.GetParameters(play)).Scene;
            if (world.Check(_scenes.Skip, new SkipScene(world.Entity, scene, by)) is null)
            {
                return scene;
            }
        }
        return null;
    }
}
