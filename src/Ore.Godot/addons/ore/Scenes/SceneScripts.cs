// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Presentation.Bodies;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Puts the scripts that scenes name on the people of these scenes: each is a <see cref="SkeletonModifier3D"/> of the game, which this hangs under their skeleton, weighs and takes away.</summary>
/// <remarks>It loads no code itself. The game gives the modifier for a name.</remarks>
public sealed partial class SceneScripts : Node
{
    // After the props, which a script can follow.
    private const int Priority = SceneProps.Priority + 1;

    private readonly WorldHost _host;
    private readonly ScenesView _scenes;
    private readonly ScriptsView _view;
    private readonly Func<EntityId, Node?> _findPlace;
    private readonly Func<string, ScriptedBody, SkeletonModifier3D?> _findScript;
    private readonly BodyModels? _models;
    private readonly List<RunningScript> _found = [];
    private readonly List<Shown> _shown = [];
    private readonly HashSet<string> _missing = [];
    private FrameFraction _fraction;
    private bool _hasScripts;

    /// <param name="host">Which shows the world.</param>
    /// <param name="scenes">The scenes of the game.</param>
    /// <param name="models">The models of the bodies on which the scripts are. With <see cref="BodyModels.Props"/> a place can be a prop.</param>
    /// <param name="findScript">Makes a new modifier for the name of a script, or gives null for none. What it gets beside the name tells of the scene and the person, for a script that needs that. It is asked again
    /// for a body that is made anew.</param>
    public SceneScripts(WorldHost host, ScenesView scenes, BodyModels models, Func<string, ScriptedBody, SkeletonModifier3D?> findScript)
        : this(host, scenes, models is null ? throw new ArgumentNullException(nameof(models)) : target => models.FindPoint(target), models.FindScriptPlace, findScript) => _models = models;

    /// <param name="host">Which shows the world.</param>
    /// <param name="scenes">The scenes of the game.</param>
    /// <param name="findPoint">Finds where a target is drawn, in world space, or gives null if it is not to be seen, as for <see cref="SceneLamps"/>.</param>
    /// <param name="findPlace">Gives for a person the child of their skeleton after which the script runs, or the skeleton for one that runs last, or null while a script is to rest, such as for somebody who
    /// is not drawn or lies limp. It is asked in each picture.</param>
    /// <param name="findScript">Makes a new modifier for the name of a script, or gives null for none. What it gets beside the name tells of the scene and the person, for a script that needs that. It is asked again
    /// for a skeleton that is made anew.</param>
    public SceneScripts(WorldHost host, ScenesView scenes, Func<BodyTarget, System.Numerics.Vector3?> findPoint, Func<EntityId, Node?> findPlace, Func<string, ScriptedBody, SkeletonModifier3D?> findScript)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(scenes);
        ArgumentNullException.ThrowIfNull(findPoint);
        ArgumentNullException.ThrowIfNull(findPlace);
        ArgumentNullException.ThrowIfNull(findScript);
        (_host, _scenes, _view, _findPlace, _findScript) = (host, scenes, new ScriptsView(scenes, findPoint), findPlace, findScript);
        ProcessPriority = Priority;
    }

    public override void _EnterTree()
    {
        _host.WorldShown += Clear;
        _host.Stepped += ClearWhileFast;
    }

    public override void _ExitTree()
    {
        _host.WorldShown -= Clear;
        _host.Stepped -= ClearWhileFast;
        Clear();
    }

    public override void _Ready() => _hasScripts = _scenes.HasScripts;

    public override void _Process(double delta)
    {
        if (!_hasScripts || _host.World is not { } world || _host.IsFastForwarding)
        {
            return;
        }
        float fraction = _fraction.Follow(world.View);
        _view.Follow(world.View, _found, (float)delta, fraction);
        for (int index = _shown.Count - 1; index >= 0; index--)
        {
            if (_shown[index].Script.HasEnded)
            {
                Free(_shown[index]);
                EndUnlessFollowed(_shown[index].Script.Who);
                _shown.RemoveAt(index);
            }
        }
        foreach (RunningScript script in _found)
        {
            Shown shown = FindShown(script);
            shown.Body.Follow(world.View, fraction);
            Show(shown, _findPlace(script.Who));
        }
    }

    private void EndUnlessFollowed(EntityId who)
    {
        if (!_found.Exists(other => other.Who == who))
        {
            _models?.EndScript(who);
        }
    }

    private Shown FindShown(RunningScript script)
    {
        foreach (Shown one in _shown)
        {
            if (one.Script == script)
            {
                return one;
            }
        }
        Shown shown = new(script);
        _shown.Add(shown);
        return shown;
    }

    private void Show(Shown shown, Node? place)
    {
        if (place is not null && (place as Skeleton3D ?? place.GetParent()) is var skeleton && skeleton.GetInstanceId() != shown.Skeleton)
        {
            Free(shown);
            // Before the game is asked, so that one that throws is asked once.
            shown.Skeleton = skeleton.GetInstanceId();
            if (_findScript(shown.Script.Name, shown.Body) is { } node)
            {
                shown.Node = node;
                if (place == skeleton)
                {
                    skeleton.AddChild(node);
                }
                else
                {
                    FindLast(shown, place).AddSibling(node);
                }
            }
            else if (_missing.Add(shown.Script.Name))
            {
                GD.PushWarning($"The game has no script '{shown.Script.Name}', which a scene has on somebody.");
            }
        }
        if (IsInstanceValid(shown.Node))
        {
            shown.Node!.Active = place is not null;
            shown.Node.Influence = shown.Script.Weight;
        }
    }

    // One that begins while another on the same skeleton goes runs after it.
    private Node FindLast(Shown shown, Node place)
    {
        Node last = place;
        foreach (Shown other in _shown)
        {
            if (other != shown && other.Skeleton == shown.Skeleton && IsInstanceValid(other.Node))
            {
                last = other.Node!;
            }
        }
        return last;
    }

    // It goes with its skeleton if that went first.
    private static void Free(Shown shown)
    {
        if (IsInstanceValid(shown.Node))
        {
            shown.Node!.Active = false;
            shown.Node.QueueFree();
        }
        shown.Node = null;
    }

    private void Clear(World world) => Clear();

    private void ClearWhileFast(World world)
    {
        if (_host.IsFastForwarding)
        {
            Clear();
        }
    }

    private void Clear()
    {
        _view.Clear();
        foreach (Shown shown in _shown)
        {
            Free(shown);
            _models?.EndScript(shown.Script.Who);
        }
        _shown.Clear();
    }

    private sealed class Shown(RunningScript script)
    {
        public RunningScript Script { get; } = script;

        public ScriptedBody Body { get; } = new(script);

        public SkeletonModifier3D? Node { get; set; }

        /// <summary>The skeleton for which the game was asked last.</summary>
        public ulong Skeleton { get; set; }
    }
}
