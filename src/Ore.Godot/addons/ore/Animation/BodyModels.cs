// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ore.Content;
using Ore.Physics.Ragdolls;
using Ore.Presentation.Bodies;
using Ore.Presentation.Debugging;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Makes the models of the bodies of a game, from its definitions and the scenes that hold the clips that they share.</summary>
public sealed class BodyModels : IDisposable
{
    // A body that nobody sees is read only once in so many steps, and at once when it comes into view.
    private const int StepsPerReadingUnseen = 8;

    // Of a body that does not say which bone its head is.
    private const float EyesAtShareOfHeight = 0.9f;

    private readonly DefinitionCatalog<BodyDefinition> _bodies;
    private readonly List<Node> _clips = [];
    private readonly List<AnimationPlayer> _players = [];
    private readonly Dictionary<string, AnimationPlayer?> _own = new(StringComparer.Ordinal);

    // FindResources reads it on the worker.
    private readonly ConcurrentDictionary<string, PackedScene?> _scenes = new(StringComparer.Ordinal);

    private readonly Dictionary<(string Clip, string Skeleton), Animation> _retargeted = [];

    // Held, since another path can ask for a clip while the wrapper that was let go is finalized. Not disposed, since a game may hold the same.
    private readonly HashSet<Animation> _originals = [];
    private readonly HashSet<DefinitionId> _prepared = [];
    private readonly Dictionary<EntityId, BodyModel> _live = [];
    private readonly FaultLog _faults = new(GD.PushError);
    private readonly WorldHost? _host;
    private readonly IBodyReader? _reader;
    private readonly Func<DefinitionId, Node3D?>? _makeHeld;
    private readonly EntityDefinitions? _entities;
    private readonly BonePose[] _poses = new BonePose[RagdollMotion.MostBones];

    /// <param name="bodies">The bodies.</param>
    /// <param name="clips">Scenes with an <see cref="AnimationPlayer"/> that has the clips that the bodies name. A name that two have is taken from the first.</param>
    /// <exception cref="InvalidOperationException">The scene has no player.</exception>
    /// <param name="host">Which shows the world. With it and a reader, the models of its bodies show what the world says that the bodies do after each
    /// step, and when a body appears. One that is off the screen is read once in eight steps.</param>
    /// <param name="reader">Reads what a body does. If it throws, that body stays as it is, with one line in the log.</param>
    /// <param name="makeHeld">Makes what a body holds, by the id of the item: see <see cref="BodyModel"/>.</param>
    /// <param name="entities">The entities of the game. With them, the model of a body that falls or lies as a ragdoll shows its bones, by the skeleton that its kind
    /// names: see <see cref="BodyModel.ShowBones"/>. Without them such a body lies as its clip does.</param>
    public BodyModels(DefinitionCatalog<BodyDefinition> bodies, IEnumerable<PackedScene> clips, WorldHost? host = null, IBodyReader? reader = null, Func<DefinitionId, Node3D?>? makeHeld = null, EntityDefinitions? entities = null)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(clips);
        _bodies = bodies;
        (_host, _reader, _makeHeld, _entities) = (host, reader, makeHeld, entities);
        foreach (PackedScene scene in clips)
        {
            Node node = scene.Instantiate();
            _clips.Add(node);
            if (node.FindFirst<AnimationPlayer>() is not { } player)
            {
                FreeClips();
                throw new InvalidOperationException("A scene of the clips has no animation player.");
            }
            _players.Add(player);
        }
        if (host is not null && reader is not null)
        {
            host.Stepped += ApplyAll;
            host.BodyAppeared += ApplyTo;
            host.BodyGone += Forget;
            host.WorldShown += ForgetAll;
            host.FramePassed += TurnToTargets;
        }
    }

    /// <summary>Whether the models that are made from now on are animated on the threads of Godot, which pays for a crowd: each model is a thread group, which runs after the main one.
    /// A node that a game puts below a model, such as what it holds, belongs to the group. Its script runs on a thread, where Godot refuses calls to nodes elsewhere. A script elsewhere
    /// that reads a bone while the frame is processed gets that of the frame before.</summary>
    public bool AnimatesOnThreads { get; set; }

    /// <summary>Where the props of scenes are drawn, so that people can look at them and reach for them. Without it nobody does.</summary>
    public SceneProps? Props { get; set; }

    /// <summary>Below which size on the screen the models that are made from now on move only in every second frame, as a share of the height of the screen, such as 0.05, or 0 for never.
    /// The size is the height of the body or, if that is more, its length from back to front, as if it was seen from the side.
    /// Half of them move in each frame. What the bodies do and where they are drawn is not changed.</summary>
    public float HalfRateBelowShareOfScreen { get; set; }

    /// <summary>Finds whose feet came down since the last call, once for each foot, and where they are. Call it in each frame. A body that is not seen has no steps.</summary>
    internal void FindSteps(List<(EntityId Who, Vector3 At)> found)
    {
        found.Clear();
        foreach ((EntityId who, BodyModel model) in _live)
        {
            for (int steps = GodotObject.IsInstanceValid(model) && model.IsInsideTree() ? model.TakeSteps() : 0; steps > 0; steps--)
            {
                found.Add((who, model.GlobalPosition));
            }
        }
    }

    /// <summary>What the bodies name that is not there: models, and clips in the scene of the clips.</summary>
    public IEnumerable<string> FindMissing()
    {
        foreach (BodyDefinition body in _bodies.All)
        {
            if (!ResourceLoader.Exists(body.Scene))
            {
                yield return $"{body.Id.Value}: scene '{body.Scene}'";
            }
            foreach ((string stance, BodyStance one) in body.Stances)
            {
                foreach (string clip in one.FindClips().Distinct().Where(clip => (body.OwnClips ? FindOwnPlayer(body.Scene) : FindPlayerWith(clip)) is not { } player || !player.HasAnimation(clip)))
                {
                    yield return $"{body.Id.Value}: clip '{clip}' of stance '{stance}'";
                }
            }
        }
    }

    /// <summary>The scenes of bodies that are not loaded yet, for an <see cref="IRegionPart.FindResources"/> that lets the threads of Godot load them. It can be called on the worker. Then call <see cref="Prepare"/> for each body in
    /// <see cref="IRegionPart.AttachAhead"/> or <see cref="IRegionPart.Attach"/>, or they are let go again. A scene that is missing is left out.</summary>
    public IEnumerable<string> FindResources(IEnumerable<DefinitionId> bodies)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        HashSet<string> found = new(StringComparer.Ordinal);
        foreach (DefinitionId body in bodies)
        {
            if (_bodies.TryGet(body, out BodyDefinition? definition) && !_scenes.ContainsKey(definition.Scene) && ResourceLoader.Exists(definition.Scene))
            {
                found.Add(definition.Scene);
            }
        }
        return found;
    }

    /// <summary>Takes the scene of a body and fits the clips of all its stances to it, which the first model of it would do otherwise. It takes some milliseconds on the main thread, and
    /// loads the scene there if nothing has. A body that is prepared already or not known costs nothing.</summary>
    public void Prepare(DefinitionId body)
    {
        if (!_bodies.TryGet(body, out BodyDefinition? definition) || _prepared.Contains(body) || FindScene(definition.Scene) is not { } scene)
        {
            return;
        }
        _prepared.Add(body);
        Node model = scene.Instantiate();
        try
        {
            if (model.FindFirst<Skeleton3D>() is { } skeleton)
            {
                string skeletonPath = model.GetPathTo(skeleton);
                foreach (string clip in definition.Stances.Values.SelectMany(static stance => stance.FindClips()).Distinct())
                {
                    FindClip(definition, clip, skeletonPath);
                }
            }
        }
        finally
        {
            model.Free();
        }
    }

    /// <summary>Makes the model of a body, or null if the body is not known or its scene is missing.</summary>
    /// <param name="body">Which body.</param>
    /// <param name="stance">The stance that it begins with if what it holds cannot be read.</param>
    /// <param name="who">Whose body it shows, which is read for what the body does.</param>
    public BodyModel? Create(DefinitionId body, string stance, EntityId who = default)
    {
        if (!_bodies.TryGet(body, out BodyDefinition? definition) || !definition.Stances.ContainsKey(stance))
        {
            return null;
        }
        if (FindScene(definition.Scene) is not { } scene)
        {
            return null;
        }
        BodyModel model = new(definition, FindStance(definition, who) ?? stance, scene, (clip, skeletonPath) => FindClip(definition, clip, skeletonPath), _makeHeld)
        {
            AnimatesOnThread = AnimatesOnThreads,
            HalfRateBelowShareOfScreen = HalfRateBelowShareOfScreen,
            StandsFrom = FindStart(who),
            ClipSkeleton = !definition.OwnClips && FindPlayerWith(definition.Stances[stance].Idle) is { } player ? _clips[_players.IndexOf(player)].FindFirst<Skeleton3D>() : null,
        };
        if (who != default && _reader is not null)
        {
            _live[who] = model;
        }
        return model;
    }

    // Multiples of the golden section are spread evenly, however many there are, and the same body gets the same one each time.
    private static float FindStart(EntityId who) => (float)(who.GetHashCode() * 0.6180339887498949 % 1);

    // A stance that is found only when the model is shown would make its tree twice.
    private string? FindStance(BodyDefinition definition, EntityId who)
    {
        if (who == default || _reader is null || _host?.World is not { } world)
        {
            return null;
        }
        try
        {
            return _reader.Read(world.View, who).Held is { } held ? definition.FindStance(held) : null;
        }
        catch (Exception error)
        {
            _faults.Write(who, _reader, error);
            return null;
        }
    }

    public void Dispose()
    {
        if (_host is not null && _reader is not null)
        {
            _host.Stepped -= ApplyAll;
            _host.BodyAppeared -= ApplyTo;
            _host.BodyGone -= Forget;
            _host.WorldShown -= ForgetAll;
            _host.FramePassed -= TurnToTargets;
        }
        _live.Clear();
        FreeClips();
        _own.Clear();
        _retargeted.Clear();
        _prepared.Clear();
        _originals.Clear();
    }

    private void FreeClips()
    {
        foreach (Node node in _clips.Where(GodotObject.IsInstanceValid))
        {
            node.Free();
        }
        _clips.Clear();
        _players.Clear();
    }

    // The node of a body that is gone stays until the end of the frame, and more steps can come before that.
    private void Forget(EntityId who, Node3D node) => _live.Remove(who);

    private void ForgetAll(World world)
    {
        _live.Clear();
        _faults.Clear();
    }

    private void ApplyAll(World world)
    {
        NoteCarried(world);
        foreach ((EntityId who, BodyModel model) in _live)
        {
            if (!GodotObject.IsInstanceValid(model))
            {
                _live.Remove(who);
            }
            else if ((model.IsSeen || (world.Tick + who.GetHashCode()) % StepsPerReadingUnseen == 0) && model.IsInsideTree())
            {
                Show(world.View, who, model);
            }
        }
    }

    // In each step, also for bodies that are not seen. Whoever has just come onto a deck is not carried yet, although it has a speed.
    private void NoteCarried(World world)
    {
        IReadOnlyList<BodyChange> changes = world.BodyChanges;
        for (int index = 0; index < changes.Count; index++)
        {
            BodyChange change = changes[index];
            if (change.Causes.HasFlag(BodyChangeCauses.Riding) && _live.TryGetValue(change.Body, out BodyModel? model))
            {
                model.NoteCarried((world.View.GetPlatformVelocity(change.Body) / world.TicksPerSecond).ToGodot());
            }
        }
    }

    private void ApplyTo(EntityId who, Node3D node)
    {
        if (_host?.World is { } world && _live.TryGetValue(who, out BodyModel? model) && GodotObject.IsInstanceValid(model) && model.IsInsideTree())
        {
            Show(world.View, who, model);
        }
    }

    // The bones come first, so that a body that falls does not lie down as its clip does before they are shown.
    private void Show(WorldView view, EntityId who, BodyModel model)
    {
        BodyReading reading;
        try
        {
            reading = _reader!.Read(view, who);
        }
        catch (Exception error)
        {
            _faults.Write(who, _reader!, error);
            return;
        }
        if (!reading.IsRagdoll)
        {
            model.StopBones();
        }
        else if (FindSkeleton(view, who) is { } skeleton && view.TryReadBones(who, _poses, out int count))
        {
            model.ShowBones(skeleton, _poses.AsSpan(0, count));
        }
        model.Apply(reading);
    }

    // In each frame, since what they look at moves between two steps too.
    private void TurnToTargets(double seconds)
    {
        foreach ((EntityId who, BodyModel model) in _live)
        {
            if (model.GazeTarget is { } target)
            {
                if (GodotObject.IsInstanceValid(model) && model.IsSeen)
                {
                    model.GazeAt(target, FindGazePoint(who, target));
                }
            }
            else
            {
                model.GazeAt(null);
            }
            Reach(who, model, BodySide.Left, model.LeftReach);
            Reach(who, model, BodySide.Right, model.RightReach);
        }
    }

    private System.Numerics.Vector3? FindGazePoint(EntityId who, in GazeTarget target) =>
        target.Second is { } second ? second.FindPoint(FindPoint(target.At, isHead: true), FindPoint(second.At, isHead: true))
        : target.At.Who == who && target.At.Bone is null ? null : FindPoint(target.At, isHead: true);

    private void Reach(EntityId who, BodyModel model, BodySide side, in ReachTarget? target)
    {
        if (target is not { } wanted)
        {
            model.ReachFor(side, null);
        }
        else if (GodotObject.IsInstanceValid(model) && model.IsSeen)
        {
            model.ReachFor(side, FindReachPoint(who, model, side, wanted), wanted.Distance, wanted.TurnsPalm);
        }
    }

    // What hangs on the arm itself would run ahead of the hand, and two hands that reach for each other would change places in each frame.
    private System.Numerics.Vector3? FindReachPoint(EntityId who, BodyModel model, BodySide side, in ReachTarget wanted)
    {
        BodyTarget target = wanted.At;
        if (wanted.Second is { } second)
        {
            return second.FindPoint(FindPointOffArm(who, model, side, target), FindPointOffArm(who, model, side, second.At));
        }
        if (FindPointOffArm(who, model, side, target) is not { } point)
        {
            return null;
        }
        if (target.Bone is { } bone && _live.TryGetValue(target.Who, out BodyModel? other) && GodotObject.IsInstanceValid(other)
            && (FindBoneThatMeets(other, BodySide.Left, bone) ?? FindBoneThatMeets(other, BodySide.Right, bone)) is { } own && model.IsOnArm(side, own)
            && model.FindBoneOfClip(own) is { } here && other.FindBoneOfClip(bone) is { } there)
        {
            return System.Numerics.Vector3.Lerp(here, there, 0.5f);
        }
        return point;

        // The bone of whoever reaches here for which the arm with that bone reaches, or null.
        string? FindBoneThatMeets(BodyModel other, BodySide otherSide, string bone) =>
            (otherSide == BodySide.Left ? other.LeftReach : other.RightReach) is { Second: null, At: { Bone: { } wanted } at } && at.Who == who && other.IsOnArm(otherSide, bone) ? wanted : null;
    }

    // Null for what hangs on the arm itself.
    private System.Numerics.Vector3? FindPointOffArm(EntityId who, BodyModel model, BodySide side, in BodyTarget target) =>
        (target.Bone is { } bone ? target.Who == who && model.IsOnArm(side, bone) : Props?.HangsOn(target.Who, who, model, side) == true) ? null : FindPoint(target, isHead: false);

    /// <summary>Gives the modifier after which a script of the game runs on somebody, or null while they are not seen, are limp or are too small on the screen for one, see <see cref="SceneScripts"/>.</summary>
    internal Node? FindScriptPlace(EntityId who) => FindShown(who)?.FindScriptPlace();

    /// <summary>Lets go of the place of a script.</summary>
    internal void EndScript(EntityId who) => FindShown(who)?.EndScript();

    private BodyModel? FindShown(EntityId who) => _live.TryGetValue(who, out BodyModel? model) && GodotObject.IsInstanceValid(model) && model.IsInsideTree() ? model : null;

    /// <summary>Finds where a target is drawn, in world space: a point, a prop, or a bone of a body. A body that has no such bone, or that this does not draw, is found at its middle.</summary>
    /// <param name="target">The target.</param>
    /// <param name="isHead">Whether a body without a named bone is found at its head.</param>
    /// <returns>The point, or null if the target is no longer there.</returns>
    public System.Numerics.Vector3? FindPoint(in BodyTarget target, bool isHead = false)
    {
        if (target.Point is { } point)
        {
            return point;
        }
        if (_host?.World?.View is not { } world || !world.Exists(target.Who))
        {
            return null;
        }
        if (Props?.FindDrawnPosition(target.Who) is { } prop)
        {
            return prop;
        }
        if (_live.TryGetValue(target.Who, out BodyModel? other) && GodotObject.IsInstanceValid(other) && other.IsVisibleInTree() && (target.Bone is { } bone ? other.FindBone(bone) : isHead ? other.FindHead() : null) is { } found)
        {
            return found;
        }
        if (_host.TryGetDrawn(target.Who, out TargetShape drawn))
        {
            return System.Numerics.Vector3.Lerp(drawn.Bottom, drawn.Middle, target.Bone is null && isHead ? 2 * EyesAtShareOfHeight : 1);
        }
        return world.TryGetTarget(target.Who, out TargetShape shape) ? shape.IsVolume ? shape.Middle : null
            : world.TryGetPosition(target.Who, out System.Numerics.Vector3 position) ? position : null;
    }

    private SkeletonDefinition? FindSkeleton(WorldView view, EntityId who) =>
        _entities is not null && _entities.TryGet(view, who, out EntityDefinition? definition) && definition.Death?.Skeleton is { } reference
            && reference.TryGet(out SkeletonDefinition? skeleton) ? skeleton : null;

    private Animation? FindClip(BodyDefinition body, string clip, string skeletonPath) => body.OwnClips
        ? FindClip(FindOwnPlayer(body.Scene), body.Scene + "|" + clip, clip, skeletonPath)
        : FindClip(FindPlayerWith(clip), clip, clip, skeletonPath);

    // The clips name their tracks by a path from their own root, which is not that of the model. One copy serves every body with that path.
    private Animation? FindClip(AnimationPlayer? player, string key, string clip, string skeletonPath)
    {
        if (_retargeted.TryGetValue((key, skeletonPath), out Animation? found))
        {
            return found;
        }
        if (player is null || !player.HasAnimation(clip))
        {
            return null;
        }
        Animation original = player.GetAnimation(clip);
        _originals.Add(original);
        Animation copy = (Animation)original.Duplicate(true);
        for (int track = 0; track < copy.GetTrackCount(); track++)
        {
            using NodePath before = copy.TrackGetPath(track);
            using NodePath path = new($"{skeletonPath}:{before.GetConcatenatedSubNames()}");
            copy.TrackSetPath(track, path);
        }
        return _retargeted[(key, skeletonPath)] = copy;
    }

    // Each is held, since the engine can take one from its cache while the wrapper that was let go is finalized.
    private PackedScene? FindScene(string path)
    {
        if (!_scenes.TryGetValue(path, out PackedScene? scene))
        {
            _scenes[path] = scene = ResourceLoader.Exists(path) ? ResourceLoader.Load<PackedScene>(path) : null;
        }
        return scene;
    }

    // A second copy of the model, which holds the clips of its own.
    private AnimationPlayer? FindOwnPlayer(string scene)
    {
        if (!_own.TryGetValue(scene, out AnimationPlayer? player))
        {
            player = null;
            if (FindScene(scene) is { } packed)
            {
                Node node = packed.Instantiate();
                _clips.Add(node);
                player = node.FindFirst<AnimationPlayer>();
            }
            _own[scene] = player;
        }
        return player;
    }

    private AnimationPlayer? FindPlayerWith(string clip) => _players.FirstOrDefault(player => player.HasAnimation(clip));
}
